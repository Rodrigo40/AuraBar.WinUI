using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace AuraBar.WinUI.Views;

public sealed partial class TimerFlyoutWindow : Window
{
    private readonly TimerService _timerService;
    private readonly ISettingsService _settings;

    private string _activeTab = "Timer";
    private int _hours;
    private int _minutes = 5;
    private int _seconds;
    private int _pomodoroMinutes = 25;
    private bool _pomodoroBreak;
    private bool _isHidden = true;

    public bool IsPopupVisible => !_isHidden;
    public bool AllowRealClose { get; set; }
    public event Action? ShowOnRobotRequested;
    public event Action? PopupHidden;

    public TimerFlyoutWindow(
        TimerService timerService,
        ISettingsService settings,
        IWindowManagerService windowManager,
        IThemeService theme)
    {
        _timerService = timerService;
        _settings = settings;
        InitializeComponent();

        var profile = ThemeProfile.GetById(settings.Current.ThemeId);
        RootGrid.RequestedTheme = ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 376, 404);
        windowManager.ApplyBackdrop(this, settings.Current.Backdrop, isLightTheme: false);

        PopupNeon.PrimaryColor = theme.ParseColor(settings.Current.BorderPrimaryHex, Color.FromArgb(255, 157, 123, 255));
        PopupNeon.SecondaryColor = theme.ParseColor(settings.Current.BorderSecondaryHex, Color.FromArgb(255, 196, 181, 253));
        PopupNeon.TertiaryColor = theme.ParseColor(settings.Current.BorderTertiaryHex, Color.FromArgb(255, 109, 74, 255));
        PopupNeon.BorderStyle = settings.Current.BarBorderStyle;
        PopupNeon.GlowSpread = settings.Current.BorderGlowSpread;
        PopupNeon.InnerRimOpacity = settings.Current.BorderInnerRimOpacity;
        PopupNeon.AnimationMode = settings.Current.NeonMode;

        ShowOnRobotCheck.IsChecked = settings.Current.MascotShowTimerCountdown;
        _timerService.StateChanged += OnTimerStateChanged;
        Closed += (_, _) => _timerService.StateChanged -= OnTimerStateChanged;

        SelectTab(_timerService.Current.Mode switch
        {
            TimerModeKind.Stopwatch when _timerService.Current.IsRunning || _timerService.Current.IsPaused => "Stopwatch",
            TimerModeKind.Pomodoro when _timerService.Current.IsRunning || _timerService.Current.IsPaused => "Pomodoro",
            _ => "Timer"
        });

        UpdateWheelLabels();
        UpdatePresetHighlights(5);
        SyncFromSnapshot(_timerService.Current);
        RebuildAlarmsUi();
    }

    private void OnTimerStateChanged(TimerStateSnapshot snap)
    {
        DispatcherQueue.TryEnqueue(() => SyncFromSnapshot(snap));
    }

    private void SyncFromSnapshot(TimerStateSnapshot snap)
    {
        bool timerActive = snap.Mode == TimerModeKind.Timer && (snap.IsRunning || snap.IsPaused);
        TimerRunningDisplay.Visibility = timerActive ? Visibility.Visible : Visibility.Collapsed;
        TimerWheelGrid.Visibility = timerActive ? Visibility.Collapsed : Visibility.Visible;
        TimerLiveBigText.Text = snap.FormattedText;
        TimerLiveStatusText.Text = snap.StatusLabel;

        if (snap.Mode == TimerModeKind.Stopwatch)
        {
            StopwatchBigText.Text = snap.FormattedText;
            LapsList.ItemsSource = _timerService.StopwatchLaps
                .Select((t, i) => $"Volta #{_timerService.StopwatchLaps.Count - i}:  {t:mm\\:ss\\.ff}")
                .ToList();
        }
        else if (snap.Mode == TimerModeKind.Pomodoro)
        {
            PomodoroBigText.Text = snap.FormattedText;
            PomodoroStatusText.Text = snap.StatusLabel;
        }

        if (_activeTab != "Alarms")
        {
            if (snap.IsRunning)
            {
                StartCircleBtn.Content = "Pausar";
                StartCircleBtn.Background = new SolidColorBrush(Color.FromArgb(65, 245, 158, 11));
                StartCircleBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 251, 191, 36));
                StartCircleBtn.Foreground = new SolidColorBrush(Color.FromArgb(255, 253, 224, 71));
            }
            else if (snap.IsPaused)
            {
                StartCircleBtn.Content = "Retomar";
                StartCircleBtn.Background = new SolidColorBrush(Color.FromArgb(65, 34, 197, 94));
                StartCircleBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 34, 197, 94));
                StartCircleBtn.Foreground = new SolidColorBrush(Color.FromArgb(255, 74, 222, 128));
            }
            else
            {
                StartCircleBtn.Content = "Iniciar";
                StartCircleBtn.Background = new SolidColorBrush(Color.FromArgb(65, 30, 90, 70));
                StartCircleBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 34, 197, 94));
                StartCircleBtn.Foreground = new SolidColorBrush(Color.FromArgb(255, 74, 222, 128));
            }
        }
    }

    private void TabBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SelectTab(tag);
    }

    private void SelectTab(string tab)
    {
        _activeTab = tab;
        PanelTimer.Visibility = tab == "Timer" ? Visibility.Visible : Visibility.Collapsed;
        PanelStopwatch.Visibility = tab == "Stopwatch" ? Visibility.Visible : Visibility.Collapsed;
        PanelPomodoro.Visibility = tab == "Pomodoro" ? Visibility.Visible : Visibility.Collapsed;
        PanelAlarms.Visibility = tab == "Alarms" ? Visibility.Visible : Visibility.Collapsed;
        BottomActionRow.Visibility = tab == "Alarms" ? Visibility.Collapsed : Visibility.Visible;

        var activeBg = new SolidColorBrush(Color.FromArgb(135, 118, 96, 165));
        var idleBg = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        var activeFg = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255));
        var idleFg = new SolidColorBrush(Color.FromArgb(215, 212, 198, 245));

        void StyleTab(Button b, bool active)
        {
            b.Background = active ? activeBg : idleBg;
            b.Foreground = active ? activeFg : idleFg;
        }

        StyleTab(TabTimerBtn, tab == "Timer");
        StyleTab(TabStopwatchBtn, tab == "Stopwatch");
        StyleTab(TabPomodoroBtn, tab == "Pomodoro");
        StyleTab(TabAlarmsBtn, tab == "Alarms");

        CancelCircleBtn.Content = tab == "Stopwatch" ? "Zerar" : "Cancelar";
        SyncFromSnapshot(_timerService.Current);
    }

    private void UpdateWheelLabels()
    {
        HourPrevBtn.Content = $"{(_hours + 23) % 24:D2}";
        HourCurrText.Text = $"{_hours:D2}";
        HourNextBtn.Content = $"{(_hours + 1) % 24:D2}";

        MinPrevBtn.Content = $"{(_minutes + 59) % 60:D2}";
        MinCurrText.Text = $"{_minutes:D2}";
        MinNextBtn.Content = $"{(_minutes + 1) % 60:D2}";

        SecPrevBtn.Content = $"{(_seconds + 59) % 60:D2}";
        SecCurrText.Text = $"{_seconds:D2}";
        SecNextBtn.Content = $"{(_seconds + 1) % 60:D2}";
    }

    private void UpdatePresetHighlights(int selectedMin)
    {
        var selBg = new SolidColorBrush(Color.FromArgb(255, 198, 168, 250));
        var selFg = new SolidColorBrush(Color.FromArgb(255, 28, 16, 48));
        var normBg = new SolidColorBrush(Color.FromArgb(100, 66, 48, 102));
        var normFg = new SolidColorBrush(Color.FromArgb(255, 241, 245, 249));

        foreach (var (btn, min) in new[] { (Preset1Btn, 1), (Preset5Btn, 5), (Preset10Btn, 10), (Preset25Btn, 25) })
        {
            bool sel = selectedMin == min;
            btn.Background = sel ? selBg : normBg;
            btn.Foreground = sel ? selFg : normFg;
        }
    }

    private void HourDec_Click(object sender, RoutedEventArgs e) { _hours = (_hours + 23) % 24; UpdateWheelLabels(); UpdatePresetHighlights(-1); }
    private void HourInc_Click(object sender, RoutedEventArgs e) { _hours = (_hours + 1) % 24; UpdateWheelLabels(); UpdatePresetHighlights(-1); }
    private void MinDec_Click(object sender, RoutedEventArgs e) { _minutes = (_minutes + 59) % 60; UpdateWheelLabels(); UpdatePresetHighlights(_hours == 0 && _seconds == 0 ? _minutes : -1); }
    private void MinInc_Click(object sender, RoutedEventArgs e) { _minutes = (_minutes + 1) % 60; UpdateWheelLabels(); UpdatePresetHighlights(_hours == 0 && _seconds == 0 ? _minutes : -1); }
    private void SecDec_Click(object sender, RoutedEventArgs e) { _seconds = (_seconds + 59) % 60; UpdateWheelLabels(); UpdatePresetHighlights(-1); }
    private void SecInc_Click(object sender, RoutedEventArgs e) { _seconds = (_seconds + 1) % 60; UpdateWheelLabels(); UpdatePresetHighlights(-1); }

    private void HourWheel_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int d = e.GetCurrentPoint(this.Content).Properties.MouseWheelDelta;
        if (d > 0) HourInc_Click(sender, e); else if (d < 0) HourDec_Click(sender, e);
        e.Handled = true;
    }

    private void MinWheel_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int d = e.GetCurrentPoint(this.Content).Properties.MouseWheelDelta;
        if (d > 0) MinInc_Click(sender, e); else if (d < 0) MinDec_Click(sender, e);
        e.Handled = true;
    }

    private void SecWheel_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int d = e.GetCurrentPoint(this.Content).Properties.MouseWheelDelta;
        if (d > 0) SecInc_Click(sender, e); else if (d < 0) SecDec_Click(sender, e);
        e.Handled = true;
    }

    private void TimerPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && int.TryParse(s, out int mins))
        {
            _hours = 0;
            _minutes = mins;
            _seconds = 0;
            UpdateWheelLabels();
            UpdatePresetHighlights(mins);
        }
    }

    private void PomodoroMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        var parts = tag.Split(':');
        if (parts.Length == 2 && int.TryParse(parts[0], out int m))
        {
            _pomodoroMinutes = m;
            _pomodoroBreak = parts[1] == "break";
            PomodoroBigText.Text = $"{m:D2}:00";
            PomodoroStatusText.Text = _pomodoroBreak ? $"Pausa configurada ({m} min)" : $"Foco configurado ({m} min)";
        }
    }

    private void StartCircleBtn_Click(object sender, RoutedEventArgs e)
    {
        bool showOnRobot = ShowOnRobotCheck.IsChecked ?? true;
        if (_settings.Current.MascotShowTimerCountdown != showOnRobot)
            _settings.Update(c => c.MascotShowTimerCountdown = showOnRobot, notify: false);

        if (_timerService.Current.IsRunning || _timerService.Current.IsPaused)
        {
            _timerService.TogglePause();
            return;
        }

        if (_activeTab == "Stopwatch")
        {
            _timerService.StartStopwatch();
        }
        else if (_activeTab == "Pomodoro")
        {
            _timerService.StartPomodoro(_pomodoroMinutes, _pomodoroBreak);
        }
        else
        {
            var dur = new TimeSpan(_hours, _minutes, _seconds);
            if (dur <= TimeSpan.Zero) dur = TimeSpan.FromMinutes(1);
            _timerService.StartCountdown(dur, TimerModeKind.Timer);
        }
    }

    private void CancelCircleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_timerService.Current.IsRunning || _timerService.Current.IsPaused)
            _timerService.StopAndReset();
        else
            Close();
    }

    private void ShowRobotNowBtn_Click(object sender, RoutedEventArgs e)
    {
        _settings.Update(c => c.MascotShowTimerCountdown = true, notify: false);
        ShowOnRobotRequested?.Invoke();
        Close();
    }

    private void LapBtn_Click(object sender, RoutedEventArgs e) => _timerService.RecordLap();

    private void AddAlarmBtn_Click(object sender, RoutedEventArgs e)
    {
        int h = double.IsNaN(AlarmHourBox.Value) ? 8 : (int)AlarmHourBox.Value;
        int m = double.IsNaN(AlarmMinBox.Value) ? 0 : (int)AlarmMinBox.Value;
        _timerService.AddAlarm(h, m, AlarmLabelBox.Text);
        AlarmLabelBox.Text = string.Empty;
        RebuildAlarmsUi();
    }

    private void RebuildAlarmsUi()
    {
        var items = new List<Grid>();
        foreach (var alarm in _timerService.Alarms)
        {
            var captured = alarm;
            var g = new Grid { Padding = new Thickness(6, 4, 6, 4) };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            var chk = new CheckBox { IsChecked = captured.IsEnabled, MinWidth = 24 };
            chk.Click += (_, _) => captured.IsEnabled = chk.IsChecked ?? false;
            sp.Children.Add(chk);
            sp.Children.Add(new TextBlock { Text = captured.FormattedTime, FontWeight = Microsoft.UI.Text.FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = captured.Label, Opacity = 0.8, VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(sp);

            var del = new Button { Content = "✕", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(8, 2, 8, 2), CornerRadius = new CornerRadius(6) };
            del.Click += (_, _) => { _timerService.RemoveAlarm(captured.Id); RebuildAlarmsUi(); };
            g.Children.Add(del);
            items.Add(g);
        }
        AlarmsListView.ItemsSource = items;
    }

    public void ShowPopup()
    {
        _isHidden = false;
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_SHOW);
        Activate();
        MenuAnimationHelper.PlayPopupEntrance(RootGrid, _settings.Current);
        SyncFromSnapshot(_timerService.Current);
    }

    public void HidePopup()
    {
        if (AllowRealClose)
        {
            Close();
            return;
        }
        _isHidden = true;
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_HIDE);
        PopupHidden?.Invoke();
    }

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            HidePopup();
            e.Handled = true;
        }
    }
}


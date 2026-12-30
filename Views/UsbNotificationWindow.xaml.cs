using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using AuraBar.WinUI.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using WinRT.Interop;

namespace AuraBar.WinUI.Views;

/// <summary>
/// Notificação flutuante estilo Dynamic Island exibida perto da RRZC BAR quando um dispositivo USB é conectado ou desconectado.
/// Não rouba foco do aplicativo atual (SW_SHOWNOACTIVATE) e pausa o auto-fechamento ao passar o mouse.
/// </summary>
public sealed partial class UsbNotificationWindow : Window
{
    private readonly ISettingsService _settings;
    private readonly IWindowManagerService _windowManager;
    private readonly ISystemControlService _systemControl;
    private readonly DispatcherQueueTimer _dismissTimer;
    private readonly IntPtr _hwnd;

    private string? _driveRootPath;
    private bool _isVisible;

    public bool AllowRealClose { get; set; }

    public UsbNotificationWindow(
        ISettingsService settings,
        IWindowManagerService windowManager,
        ISystemControlService systemControl)
    {
        _settings = settings;
        _windowManager = windowManager;
        _systemControl = systemControl;
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);
        _windowManager.ConfigurePopupWindow(this, 390, 82, alwaysOnTop: true);

        _dismissTimer = DispatcherQueue.CreateTimer();
        _dismissTimer.Tick += (_, _) => HideToast();
    }

    public void ShowNotification(UsbDeviceEventInfo info)
    {
        var cfg = _settings.Current;
        var profile = ThemeProfile.GetById(cfg.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        _windowManager.ApplyBackdrop(this, cfg.Backdrop, profile.IsLightTheme);

        _driveRootPath = info.DriveRootPath;

        if (info.IsConnected)
        {
            var green = Color.FromArgb(255, 74, 222, 128);
            var emerald = Color.FromArgb(255, 16, 185, 129);
            HeaderText.Text = "🔌 USB CONECTADO";
            HeaderText.Foreground = new SolidColorBrush(green);
            StatusIcon.Glyph = "\uE88E";
            StatusIcon.Foreground = new SolidColorBrush(green);
            IconBadge.Background = new SolidColorBrush(Color.FromArgb(48, 34, 197, 94));
            ToastNeon.PrimaryColor = green;
            ToastNeon.SecondaryColor = emerald;
            ToastNeon.TertiaryColor = Color.FromArgb(255, 56, 189, 248);
        }
        else
        {
            var rose = Color.FromArgb(255, 251, 113, 133);
            var amber = Color.FromArgb(255, 249, 115, 22);
            HeaderText.Text = "⏏️ USB DESCONECTADO";
            HeaderText.Foreground = new SolidColorBrush(rose);
            StatusIcon.Glyph = "\uE711";
            StatusIcon.Foreground = new SolidColorBrush(rose);
            IconBadge.Background = new SolidColorBrush(Color.FromArgb(48, 251, 113, 133));
            ToastNeon.PrimaryColor = rose;
            ToastNeon.SecondaryColor = amber;
            ToastNeon.TertiaryColor = Color.FromArgb(255, 168, 85, 247);
        }

        DeviceNameText.Text = info.DeviceName;
        SubtitleText.Text = info.Subtitle;
        OpenDriveBtn.Visibility = (info.IsConnected && !string.IsNullOrWhiteSpace(_driveRootPath))
            ? Visibility.Visible
            : Visibility.Collapsed;

        int width = OpenDriveBtn.Visibility == Visibility.Visible ? 430 : 386;
        _windowManager.PositionPopupNearMainBar(this, width, 84);

        _isVisible = true;
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNOACTIVATE);
        NativeMethods.SetWindowPos(
            _hwnd, NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

        MenuAnimationHelper.PlayPopupEntrance(SurfaceBorder, cfg);

        _dismissTimer.Stop();
        _dismissTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(cfg.UsbNotificationSeconds, 2.0, 12.0));
        _dismissTimer.Start();
    }

    public void HideToast()
    {
        _dismissTimer.Stop();
        if (AllowRealClose)
        {
            Close();
            return;
        }
        _isVisible = false;
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
    }

    private void RootGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (_isVisible)
            _dismissTimer.Stop();
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (_isVisible)
        {
            _dismissTimer.Interval = TimeSpan.FromSeconds(2.2);
            _dismissTimer.Start();
        }
    }

    private void OpenDriveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_driveRootPath))
            _systemControl.LaunchTarget(_driveRootPath);
        HideToast();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HideToast();
}


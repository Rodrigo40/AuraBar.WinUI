using System.Diagnostics;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using AuraBar.WinUI.Services;
using AuraBar.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace AuraBar.WinUI.Views;

public sealed partial class ControlCenterWindow : Window
{
    private readonly MainBarViewModel _vm;
    private readonly ISettingsService _settings;
    private readonly IWindowManagerService _windowManager;
    private readonly ISystemControlService _systemControl;
    private readonly IThemeService _theme;
    private readonly MediaControlService _mediaService;

    private readonly Dictionary<string, (ToggleButton? Toggle, TextBlock? SubText, FontIcon? Icon)> _statefulTiles = new(StringComparer.OrdinalIgnoreCase);
    private bool _updatingUi = true;
    private bool _powerSaverActive;
    private bool _isHidden = true;

    public bool IsPopupVisible => !_isHidden;
    public bool AllowRealClose { get; set; }
    public event Action? PopupHidden;

    public event Action<string>? OpenSettingsTabRequested;
    public event Action? OpenSearchRequested;
    public event Action? OpenAiRequested;
    public event Action? OpenTimerRequested;
    public event Action? OpenClipboardRequested;
    public event Action? OpenAppDrawerRequested;
    public event Action? OpenScreenSelectRequested;
    public event Action? OpenVoiceAssistantRequested;

    public ControlCenterWindow(
        MainBarViewModel vm,
        ISettingsService settings,
        IWindowManagerService windowManager,
        ISystemControlService systemControl,
        IThemeService theme,
        MediaControlService mediaService)
    {
        _vm = vm;
        _settings = settings;
        _windowManager = windowManager;
        _systemControl = systemControl;
        _theme = theme;
        _mediaService = mediaService;
        _updatingUi = true;
        InitializeComponent();

        _settings.SettingsChanged += OnSettingsChanged;
        Closed += (_, _) => _settings.SettingsChanged -= OnSettingsChanged;

        ApplyVisualConfig(_settings.Current);
        RebuildTiles(_settings.Current);

        _ = LoadStateAsync();
    }

    public void ShowPopup()
    {
        _isHidden = false;
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
        Activate();
        MenuAnimationHelper.PlayPopupEntrance(SurfaceBorder, _settings.Current);
        _ = LoadStateAsync();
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
        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
        PopupHidden?.Invoke();
    }

    private void OnSettingsChanged(AppSettings cfg)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ApplyVisualConfig(cfg);
            RebuildTiles(cfg);
            SyncUiFromVm();
        });
    }

    private void ApplyVisualConfig(AppSettings cfg)
    {
        var profile = ThemeProfile.GetById(cfg.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;

        int cols = Math.Clamp(cfg.ControlCenterColumns, 2, 4);
        int totalTiles = (cfg.ControlCenterTileIds?.Count ?? 0) + (cfg.ControlCenterCustomTiles?.Count ?? 0);
        int rows = Math.Max(1, (int)Math.Ceiling(totalTiles / (double)cols));
        int tileH = cfg.ControlCenterTileStyle == ControlCenterTileStyle.PillCompact ? 50 : 62;
        int gridH = Math.Min(300, rows * (tileH + 8));
        int width = (int)Math.Clamp(cfg.ControlCenterWidth, 380, 640);
        int height = 108 + gridH
            + (cfg.ControlCenterShowAudioSliders ? 104 : 0)
            + (cfg.ControlCenterShowSystemFooter ? 28 : 0)
            + (MediaMiniCard.Visibility == Visibility.Visible ? 56 : 0);

        _windowManager.ConfigurePopupWindow(this, width, Math.Clamp(height, 260, 660));
        _windowManager.ApplyBackdrop(this, cfg.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = _theme.ParseColor(cfg.BorderPrimaryHex, Color.FromArgb(255, 139, 116, 184));
        PopupNeon.SecondaryColor = _theme.ParseColor(cfg.BorderSecondaryHex, Color.FromArgb(255, 111, 90, 158));
        PopupNeon.TertiaryColor = _theme.ParseColor(cfg.BorderTertiaryHex, Color.FromArgb(255, 157, 132, 204));
        PopupNeon.BorderStyle = cfg.BarBorderStyle;
        PopupNeon.BorderThicknessValue = cfg.BorderThickness;
        PopupNeon.BorderOpacity = cfg.BorderOpacity;
        PopupNeon.GlowIntensity = Math.Max(0.3, cfg.NeonIntensity);
        PopupNeon.GlowSpread = cfg.BorderGlowSpread;
        PopupNeon.InnerRimOpacity = cfg.BorderInnerRimOpacity;
        PopupNeon.ShowOuterShadow = cfg.BorderShowOuterShadow;
        PopupNeon.ShadowOpacity = cfg.BorderShadowOpacity;
        PopupNeon.EnableMouseSpotlight = cfg.EnableMouseSpotlight;
        PopupNeon.EnableAmbientAurora = cfg.EnableAmbientAurora;
        PopupNeon.AmbientAuroraOpacity = cfg.AmbientAuroraOpacity;
        PopupNeon.AnimationSpeed = cfg.NeonSpeed;
        PopupNeon.AnimationMode = cfg.NeonMode == NeonAnimationMode.None
            ? NeonAnimationMode.StaticGlow
            : cfg.NeonMode;

        AudioSlidersCard.Visibility = cfg.ControlCenterShowAudioSliders ? Visibility.Visible : Visibility.Collapsed;
        SystemFooterGrid.Visibility = cfg.ControlCenterShowSystemFooter ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RebuildTiles(AppSettings cfg)
    {
        TilesGrid.Children.Clear();
        TilesGrid.RowDefinitions.Clear();
        TilesGrid.ColumnDefinitions.Clear();
        _statefulTiles.Clear();

        int cols = Math.Clamp(cfg.ControlCenterColumns, 2, 4);
        for (int c = 0; c < cols; c++)
            TilesGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var builtInIds = (cfg.ControlCenterTileIds is { Count: > 0 }
            ? cfg.ControlCenterTileIds
            : AppSettings.CreateDefaultControlCenterTileIds())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var customTiles = cfg.ControlCenterCustomTiles ?? [];
        int totalCount = builtInIds.Count + customTiles.Count;
        int rows = Math.Max(1, (int)Math.Ceiling(totalCount / (double)cols));
        for (int r = 0; r < rows; r++)
            TilesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var accentColor = _theme.ParseColor(cfg.BorderPrimaryHex, Color.FromArgb(255, 196, 181, 253));
        bool compact = cfg.ControlCenterTileStyle == ControlCenterTileStyle.PillCompact;
        bool neonOutline = cfg.ControlCenterTileStyle == ControlCenterTileStyle.NeonOutline;
        double tileHeight = compact ? 48 : 60;
        var tileRadius = new CornerRadius(compact ? 16 : 12);

        int idx = 0;
        foreach (var id in builtInIds)
        {
            var el = CreateBuiltInTile(id, tileHeight, tileRadius, compact, neonOutline, accentColor);
            if (el == null) continue;
            MenuAnimationHelper.AttachInteractiveEffects(el, () => _settings.Current);
            Grid.SetRow(el, idx / cols);
            Grid.SetColumn(el, idx % cols);
            TilesGrid.Children.Add(el);
            idx++;
        }

        foreach (var custom in customTiles)
        {
            var el = CreateCustomTile(custom, tileHeight, tileRadius, compact, neonOutline);
            MenuAnimationHelper.AttachInteractiveEffects(el, () => _settings.Current);
            Grid.SetRow(el, idx / cols);
            Grid.SetColumn(el, idx % cols);
            TilesGrid.Children.Add(el);
            idx++;
        }
    }

    private FrameworkElement? CreateBuiltInTile(
        string rawId,
        double height,
        CornerRadius radius,
        bool compact,
        bool neonOutline,
        Color accentColor)
    {
        string id = rawId.ToLowerInvariant();
        var cat = AppSettings.AllControlCenterTilesCatalog.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrEmpty(cat.Id)) return null;

        bool isStateful = id is "wifi" or "bluetooth" or "airplane" or "hotspot" or "location" or "camera" or "darkmode" or "mic" or "powersaver";
        var borderBrush = neonOutline
            ? new SolidColorBrush(Color.FromArgb(145, accentColor.R, accentColor.G, accentColor.B))
            : new SolidColorBrush(Color.FromArgb(36, 255, 255, 255));
        var bgBrush = new SolidColorBrush(neonOutline ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(30, 255, 255, 255));

        var icon = new FontIcon
        {
            Glyph = cat.Glyph,
            FontSize = compact ? 14.5 : 16,
            Foreground = new SolidColorBrush(accentColor)
        };
        var title = new TextBlock
        {
            Text = cat.Label,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = compact ? 11.5 : 12,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var sub = new TextBlock
        {
            Text = isStateful ? "..." : cat.Category,
            FontSize = 10,
            Opacity = 0.72,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Visibility = compact ? Visibility.Collapsed : Visibility.Visible
        };

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        textStack.Children.Add(title);
        textStack.Children.Add(sub);

        var contentStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        contentStack.Children.Add(icon);
        contentStack.Children.Add(textStack);

        if (isStateful)
        {
            var toggle = new ToggleButton
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Height = height,
                CornerRadius = radius,
                Padding = new Thickness(10, 0, 10, 0),
                Background = bgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(neonOutline ? 1.2 : 0.8),
                Content = contentStack
            };
            ToolTipService.SetToolTip(toggle, cat.Label);
            toggle.Click += async (_, _) => await HandleTileClickAsync(id);
            _statefulTiles[id] = (toggle, sub, icon);
            return toggle;
        }
        else
        {
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Height = height,
                CornerRadius = radius,
                Padding = new Thickness(10, 0, 10, 0),
                Background = bgBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(neonOutline ? 1.2 : 0.8),
                Content = contentStack
            };
            ToolTipService.SetToolTip(btn, cat.Label);
            btn.Click += async (_, _) => await HandleTileClickAsync(id);
            return btn;
        }
    }

    private FrameworkElement CreateCustomTile(
        ControlCenterCustomTile custom,
        double height,
        CornerRadius radius,
        bool compact,
        bool neonOutline)
    {
        var accent = _theme.ParseColor(custom.AccentHex, Color.FromArgb(255, 196, 181, 253));
        UIElement iconVisual;
        if (!string.IsNullOrWhiteSpace(custom.IconGlyph) && custom.IconGlyph.Length == 1 && custom.IconGlyph[0] >= 0xE000)
        {
            iconVisual = new FontIcon { Glyph = custom.IconGlyph, FontSize = compact ? 14.5 : 16, Foreground = new SolidColorBrush(accent) };
        }
        else
        {
            iconVisual = new TextBlock { Text = string.IsNullOrWhiteSpace(custom.IconGlyph) ? "⚡" : custom.IconGlyph, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
        }

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        textStack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(custom.Label) ? "Atalho" : custom.Label,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = compact ? 11.5 : 12,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        if (!compact)
        {
            textStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(custom.Subtitle) ? "Personalizado" : custom.Subtitle,
                FontSize = 10,
                Opacity = 0.72,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(iconVisual);
        content.Children.Add(textStack);

        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Height = height,
            CornerRadius = radius,
            Padding = new Thickness(10, 0, 10, 0),
            Background = new SolidColorBrush(Color.FromArgb(30, accent.R, accent.G, accent.B)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(neonOutline ? (byte)155 : (byte)65, accent.R, accent.G, accent.B)),
            BorderThickness = new Thickness(neonOutline ? 1.2 : 0.8),
            Content = content
        };
        ToolTipService.SetToolTip(btn, $"{custom.Label} ({custom.TargetPath})");
        btn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(custom.TargetPath))
            {
                _systemControl.LaunchTarget(custom.TargetPath, custom.Arguments);
                FeedbackText.Text = $"Abrindo {custom.Label}...";
            }
        };
        return btn;
    }

    private async Task HandleTileClickAsync(string id)
    {
        switch (id)
        {
            case "wifi":
                await _vm.ToggleWifiAsync();
                break;
            case "bluetooth":
                await _vm.ToggleBluetoothAsync();
                break;
            case "airplane":
                await _vm.ToggleAirplaneDirectAsync();
                break;
            case "hotspot":
                await _vm.ToggleHotspotAsync();
                break;
            case "location":
                _vm.ToggleLocation();
                break;
            case "camera":
                _vm.ToggleCamera();
                break;
            case "mic":
                _vm.ToggleMic();
                break;
            case "darkmode":
                _vm.ToggleDarkMode();
                break;
            case "powersaver":
                _powerSaverActive = !_powerSaverActive;
                string guid = _powerSaverActive
                    ? "a1841308-3541-4fab-bc81-f71556f20b4a"
                    : "381b4222-f694-41f0-9685-ff5bb260df2e";
                RunSilentCommand("powercfg.exe", $"/setactive {guid}");
                FeedbackText.Text = _powerSaverActive ? "Economia de Energia ativada" : "Modo Equilibrado restaurado";
                break;
            case "screenshot":
                HidePopup();
                _vm.CaptureScreen();
                return;
            case "clipboard":
                HidePopup();
                OpenClipboardRequested?.Invoke();
                return;
            case "timer":
                HidePopup();
                OpenTimerRequested?.Invoke();
                return;
            case "screenread":
                HidePopup();
                OpenScreenSelectRequested?.Invoke();
                return;
            case "voice":
                HidePopup();
                OpenVoiceAssistantRequested?.Invoke();
                return;
            case "appdrawer":
                HidePopup();
                OpenAppDrawerRequested?.Invoke();
                return;
            case "search":
                HidePopup();
                OpenSearchRequested?.Invoke();
                return;
            case "ai":
                HidePopup();
                OpenAiRequested?.Invoke();
                return;
            case "terminal":
                _systemControl.LaunchTarget("wt.exe");
                FeedbackText.Text = "Terminal aberto";
                break;
            case "explorer":
                _systemControl.LaunchTarget("explorer.exe");
                FeedbackText.Text = "Explorador aberto";
                break;
            case "notepad":
                _systemControl.LaunchTarget("notepad.exe");
                FeedbackText.Text = "Bloco de Notas aberto";
                break;
            case "trash":
                _systemControl.LaunchTarget("shell:RecycleBinFolder");
                FeedbackText.Text = "Lixeira aberta";
                break;
            case "notifications":
                SendKeyCombo(NativeMethods.VK_LWIN, NativeMethods.VK_N);
                break;
            case "update":
                RunSilentCommand("UsoClient.exe", "StartScan");
                FeedbackText.Text = "Verificando atualizações do Windows...";
                break;
            case "lock":
                HidePopup();
                _vm.LockWorkstation();
                return;
            case "settings":
                HidePopup();
                OpenSettingsTabRequested?.Invoke("General");
                return;
        }

        SyncUiFromVm();
    }

    private async Task LoadStateAsync()
    {
        await _vm.RefreshFullControlStateAsync();
        await RefreshMediaCardAsync();
        SyncUiFromVm();
    }

    private async Task RefreshMediaCardAsync()
    {
        if (!_settings.Current.ControlCenterShowMediaCard)
        {
            MediaMiniCard.Visibility = Visibility.Collapsed;
            return;
        }

        var snap = await _mediaService.RefreshAsync();
        if (snap.HasSession && !string.IsNullOrWhiteSpace(snap.Title))
        {
            MediaMiniCard.Visibility = Visibility.Visible;
            CcMediaTitle.Text = snap.Title;
            CcMediaArtist.Text = string.IsNullOrWhiteSpace(snap.Artist) ? snap.SourceApp : snap.Artist;
            CcMediaPlayIcon.Glyph = snap.IsPlaying ? "\uE769" : "\uE768";
        }
        else
        {
            MediaMiniCard.Visibility = Visibility.Collapsed;
        }
    }

    private void SyncUiFromVm()
    {
        _updatingUi = true;
        try
        {
            void SetTile(string id, bool active, string subtitle)
            {
                if (_statefulTiles.TryGetValue(id, out var t))
                {
                    if (t.Toggle != null) t.Toggle.IsChecked = active;
                    if (t.SubText != null) t.SubText.Text = subtitle;
                }
            }

            SetTile("wifi", _vm.WifiEnabled, _vm.WifiEnabled ? _vm.WifiSsid : "Desativado");
            SetTile("bluetooth", _vm.BluetoothEnabled, _vm.BluetoothEnabled ? "Ativado" : "Desativado");
            SetTile("airplane", _vm.AirplaneModeActive, _vm.AirplaneModeActive ? "Ativo" : "Desativado");
            SetTile("hotspot", _vm.HotspotEnabled, _vm.HotspotEnabled ? "Compartilhando" : "Desativado");
            SetTile("location", _vm.LocationAllowed, _vm.LocationAllowed ? "Permitida" : "Bloqueada");
            SetTile("camera", _vm.CameraAllowed, _vm.CameraAllowed ? "Permitida" : "Bloqueada");
            SetTile("mic", !_vm.MicMuted, _vm.MicMuted ? "Silenciado" : "Ativo");
            SetTile("darkmode", _vm.DarkModeEnabled, _vm.DarkModeEnabled ? "Escuro" : "Claro");
            SetTile("powersaver", _powerSaverActive, _powerSaverActive ? "Econômico" : "Equilibrado");

            MasterSlider.Value = _vm.MasterVolume;
            MasterValText.Text = $"{Math.Round(_vm.MasterVolume)}%";
            MasterIcon.Glyph = _vm.MasterMuted ? "\uE74F" : "\uE767";

            MicSlider.Value = _vm.MicVolume;
            MicValText.Text = $"{Math.Round(_vm.MicVolume)}%";
            MicIcon.Glyph = _vm.MicMuted ? "\uF781" : "\uE720";

            SystemFooterStats.Text = _vm.HasBattery
                ? $"CPU {_vm.CpuPercent}% • RAM {_vm.RamPercent}% • 🔋 {_vm.BatteryPercent}%"
                : $"CPU {_vm.CpuPercent}% • RAM {_vm.RamPercent}%";

            if (!string.IsNullOrWhiteSpace(_vm.ControlFeedback))
                FeedbackText.Text = _vm.ControlFeedback;
        }
        finally
        {
            _updatingUi = false;
        }
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(RootGrid).Position;
        PopupNeon.SetPointerPosition(pt.X, pt.Y, true);
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
        => PopupNeon.SetPointerPosition(-1, -1, false);

    private void ConfigureCenterBtn_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        OpenSettingsTabRequested?.Invoke("ControlCenter");
    }

    private async void CcMediaPrev_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.PreviousTrackAsync();
        await Task.Delay(180);
        await RefreshMediaCardAsync();
    }

    private async void CcMediaPlayPause_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.TogglePlayPauseAsync();
        await Task.Delay(180);
        await RefreshMediaCardAsync();
    }

    private async void CcMediaNext_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.NextTrackAsync();
        await Task.Delay(180);
        await RefreshMediaCardAsync();
    }

    private void MasterMuteBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.ToggleMasterMute();
        SyncUiFromVm();
    }

    private void MicMuteBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.ToggleMic();
        SyncUiFromVm();
    }

    private void MasterSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_updatingUi) return;
        _vm.UpdateMasterVolume(e.NewValue);
        MasterValText.Text = $"{Math.Round(e.NewValue)}%";
    }

    private void MicSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_updatingUi) return;
        _vm.UpdateMicVolume(e.NewValue);
        MicValText.Text = $"{Math.Round(e.NewValue)}%";
    }

    private static void SendKeyCombo(byte modifierVk, byte keyVk)
    {
        try
        {
            NativeMethods.keybd_event(modifierVk, 0, 0, UIntPtr.Zero);
            NativeMethods.keybd_event(keyVk, 0, 0, UIntPtr.Zero);
            NativeMethods.keybd_event(keyVk, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
            NativeMethods.keybd_event(modifierVk, 0, NativeMethods.KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        catch { }
    }

    private static void RunSilentCommand(string fileName, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch { }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HidePopup();
}

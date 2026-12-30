using System.Collections.ObjectModel;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuraBar.WinUI.ViewModels;

public sealed partial class MainBarViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly ISystemControlService _systemControl;
    private readonly IThemeService _themeService;

    public MarqueeViewModel Marquee { get; }
    public ObservableCollection<PinnedApp> PinnedApps { get; } = [];

    [ObservableProperty] private string _clockText = DateTime.Now.ToString("HH:mm");
    [ObservableProperty] private string _statsText = "CPU --% • RAM --%";
    [ObservableProperty] private int _cpuPercent;
    [ObservableProperty] private int _ramPercent;
    [ObservableProperty] private int _batteryPercent = 100;
    [ObservableProperty] private bool _batteryCharging;
    [ObservableProperty] private bool _hasBattery;
    [ObservableProperty] private string _controlFeedback = string.Empty;

    [ObservableProperty] private bool _isPositionLocked;
    [ObservableProperty] private bool _isVerticalOrientation;
    [ObservableProperty] private bool _showDock = true;
    [ObservableProperty] private bool _showMarquee = true;
    [ObservableProperty] private bool _showQuickToggles = true;
    [ObservableProperty] private bool _showSearchButton = true;
    [ObservableProperty] private bool _showAiButton = true;
    [ObservableProperty] private bool _showSystemStats = true;
    [ObservableProperty] private bool _showClock = true;

    // Estado real dos controles do Windows
    [ObservableProperty] private bool _micMuted;
    [ObservableProperty] private double _micVolume = 100;
    [ObservableProperty] private bool _masterMuted;
    [ObservableProperty] private double _masterVolume = 60;
    [ObservableProperty] private bool _cameraAllowed = true;
    [ObservableProperty] private bool _locationAllowed = true;
    [ObservableProperty] private bool _darkModeEnabled = true;
    [ObservableProperty] private bool _wifiEnabled;
    [ObservableProperty] private string _wifiSsid = "Wi-Fi";
    [ObservableProperty] private bool _bluetoothEnabled;
    [ObservableProperty] private bool _hotspotEnabled;

    public event Action? OpenSettingsRequested;
    public event Action? ToggleControlCenterRequested;
    public event Action? ToggleSearchRequested;
    public event Action<string?>? OpenAiRequested;
    public event Action? DockAppsChanged;

    public MainBarViewModel(
        ISettingsService settings,
        ISystemControlService systemControl,
        IThemeService themeService,
        MarqueeViewModel marquee)
    {
        _settings = settings;
        _systemControl = systemControl;
        _themeService = themeService;
        Marquee = marquee;

        SyncFromSettings(_settings.Current);
        _settings.SettingsChanged += SyncFromSettings;
    }

    public void SyncFromSettings(AppSettings cfg)
    {
        IsPositionLocked = cfg.IsPositionLocked;
        IsVerticalOrientation = cfg.Position is DockEdge.Left or DockEdge.Right;
        ShowDock = cfg.ShowDock;
        ShowMarquee = cfg.ShowMarquee && !IsVerticalOrientation;
        ShowQuickToggles = cfg.ShowQuickToggles;
        ShowSearchButton = cfg.ShowSearchButton;
        ShowAiButton = cfg.ShowAiButton;
        ShowSystemStats = cfg.ShowSystemStats && !IsVerticalOrientation;
        ShowClock = cfg.ShowClock;

        PinnedApps.Clear();
        foreach (var app in cfg.PinnedApps)
            PinnedApps.Add(app);

        DockAppsChanged?.Invoke();
    }

    private static readonly System.Globalization.CultureInfo PtBrCulture = new("pt-BR");
    private int _telemetryTickCount;

    public void RefreshClockOnly()
    {
        var cfg = _settings.Current;
        var now = DateTime.Now;
        string timePart = now.ToString(cfg.ShowSeconds ? "HH:mm:ss" : "HH:mm", PtBrCulture);
        if (cfg.ShowDateInClock)
        {
            string datePart = now.ToString("ddd dd MMM", PtBrCulture).Replace(".", string.Empty);
            ClockText = $"{datePart}  {timePart}";
        }
        else
        {
            ClockText = timePart;
        }
    }

    public async Task RefreshTelemetryAndClockAsync()
    {
        RefreshClockOnly();
        var cfg = _settings.Current;
        _telemetryTickCount++;

        // Coleta CPU/RAM/Bateria, CoreAudio e processos rodando fora da thread de UI para 0 engasgos
        bool checkRunning = cfg.ShowRunningIndicators && cfg.ShowDock && !cfg.CollapseAppsToDrawer && (_telemetryTickCount % 3 == 1);
        var procNamesToCheck = checkRunning
            ? PinnedApps.Where(a => !string.IsNullOrWhiteSpace(a.ProcessName)).Select(a => a.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : null;

        var (stats, quickState, runningSet) = await Task.Run(() =>
        {
            var s = _systemControl.ReadSystemStats();
            var q = _systemControl.ReadQuickState();
            HashSet<string>? running = null;
            if (procNamesToCheck is { Count: > 0 })
            {
                running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in System.Diagnostics.Process.GetProcesses())
                {
                    try { running.Add(p.ProcessName); }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            return (s, q, running);
        });

        CpuPercent = stats.CpuPercent;
        RamPercent = stats.MemoryPercent;
        HasBattery = stats.BatteryPercent.HasValue;
        BatteryPercent = stats.BatteryPercent ?? 100;
        BatteryCharging = stats.IsCharging;
        StatsText = stats.CompactSummary;
        Marquee.UpdateSystemStats(stats);

        MicMuted = quickState.MicMuted;
        MicVolume = quickState.MicVolume;
        MasterMuted = quickState.MasterMuted;
        MasterVolume = quickState.MasterVolume;
        CameraAllowed = quickState.CameraAllowed;
        LocationAllowed = quickState.LocationAllowed;
        DarkModeEnabled = quickState.DarkModeEnabled;

        if (runningSet != null)
        {
            foreach (var app in PinnedApps)
            {
                if (!string.IsNullOrWhiteSpace(app.ProcessName))
                    app.IsRunning = runningSet.Contains(app.ProcessName);
            }
        }
    }

    public void RefreshTelemetryAndClock()
    {
        RefreshClockOnly();
        var stats = _systemControl.ReadSystemStats();
        CpuPercent = stats.CpuPercent;
        RamPercent = stats.MemoryPercent;
        HasBattery = stats.BatteryPercent.HasValue;
        BatteryPercent = stats.BatteryPercent ?? 100;
        BatteryCharging = stats.IsCharging;
        StatsText = stats.CompactSummary;
        Marquee.UpdateSystemStats(stats);
        RefreshQuickControlState();
    }

    public void RefreshQuickControlState()
    {
        var state = _systemControl.ReadQuickState();
        MicMuted = state.MicMuted;
        MicVolume = state.MicVolume;
        MasterMuted = state.MasterMuted;
        MasterVolume = state.MasterVolume;
        CameraAllowed = state.CameraAllowed;
        LocationAllowed = state.LocationAllowed;
        DarkModeEnabled = state.DarkModeEnabled;
    }

    public async Task RefreshFullControlStateAsync()
    {
        var state = await _systemControl.ReadFullStateAsync();
        MicMuted = state.MicMuted;
        MicVolume = state.MicVolume;
        MasterMuted = state.MasterMuted;
        MasterVolume = state.MasterVolume;
        CameraAllowed = state.CameraAllowed;
        LocationAllowed = state.LocationAllowed;
        DarkModeEnabled = state.DarkModeEnabled;
        WifiEnabled = state.WifiEnabled;
        WifiSsid = state.WifiSsid;
        BluetoothEnabled = state.BluetoothEnabled;
        HotspotEnabled = state.HotspotEnabled;
    }

    [RelayCommand]
    public void LaunchApp(PinnedApp? app)
    {
        if (app == null) return;
        _systemControl.LaunchTarget(app.TargetPath, app.Arguments, app.WorkingDirectory);
    }

    [RelayCommand]
    public void RemovePinnedApp(PinnedApp? app)
    {
        if (app == null) return;
        _settings.Update(cfg => cfg.PinnedApps.RemoveAll(a => a.Id == app.Id));
    }

    public void PinFilePath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;
        string name = Path.GetFileNameWithoutExtension(filePath);
        if (string.IsNullOrWhiteSpace(name)) name = "Atalho";

        var newApp = new PinnedApp
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = name,
            TargetPath = filePath,
            IconGlyph = "\uE71D",
            AccentHex = "#38BDF8",
            UseRealIcon = true,
            ProcessName = Path.GetFileNameWithoutExtension(filePath)
        };

        _settings.Update(cfg => cfg.PinnedApps.Add(newApp));
    }

    [RelayCommand]
    public void TogglePositionLock()
    {
        _settings.Update(cfg => cfg.IsPositionLocked = !cfg.IsPositionLocked);
    }

    [RelayCommand]
    public void SetDockEdge(string? edgeName)
    {
        if (Enum.TryParse<DockEdge>(edgeName, true, out var edge))
        {
            _settings.Update(cfg => cfg.Position = edge);
        }
    }

    [RelayCommand]
    public void ToggleAutoHide()
    {
        _settings.Update(cfg => cfg.AutoHide = !cfg.AutoHide);
    }

    [RelayCommand]
    public void ToggleMic()
    {
        _systemControl.ToggleMicrophoneMute(out bool muted);
        MicMuted = muted;
        ControlFeedback = muted ? "Microfone silenciado" : "Microfone ativo";
    }

    [RelayCommand]
    public void ToggleMasterMute()
    {
        _systemControl.ToggleMasterMute(out bool muted);
        MasterMuted = muted;
        ControlFeedback = muted ? "Áudio principal mudo" : "Áudio principal ativo";
    }

    public void UpdateMasterVolume(double value)
    {
        MasterVolume = value;
        _systemControl.SetMasterVolume(value);
    }

    public void UpdateMicVolume(double value)
    {
        MicVolume = value;
        _systemControl.SetMicrophoneVolume(value);
    }

    [RelayCommand]
    public void ToggleCamera()
    {
        _systemControl.ToggleCameraAccess(out bool allowed);
        CameraAllowed = allowed;
        ControlFeedback = allowed ? "Acesso à câmera permitido" : "Acesso à câmera bloqueado (Privacidade)";
    }

    [RelayCommand]
    public void ToggleLocation()
    {
        _systemControl.ToggleLocationAccess(out bool allowed);
        LocationAllowed = allowed;
        ControlFeedback = allowed ? "Localização permitida" : "Localização bloqueada";
    }

    [RelayCommand]
    public void ToggleDarkMode()
    {
        _systemControl.ToggleDarkMode(out bool dark);
        DarkModeEnabled = dark;
        ControlFeedback = dark ? "Modo Escuro do Windows ativado" : "Modo Claro do Windows ativado";
    }

    [ObservableProperty] private bool _airplaneModeActive;

    [RelayCommand]
    public async Task ToggleWifiAsync()
    {
        var (_, state, msg) = await _systemControl.SetWifiStateAsync(!WifiEnabled);
        WifiEnabled = state;
        ControlFeedback = msg;
    }

    [RelayCommand]
    public async Task ToggleBluetoothAsync()
    {
        var (_, state, msg) = await _systemControl.SetBluetoothStateAsync(!BluetoothEnabled);
        BluetoothEnabled = state;
        ControlFeedback = msg;
    }

    public async Task ToggleAirplaneDirectAsync()
    {
        bool enableAirplane = !AirplaneModeActive;
        AirplaneModeActive = enableAirplane;
        var (_, wifiState, _) = await _systemControl.SetWifiStateAsync(!enableAirplane);
        var (_, btState, _) = await _systemControl.SetBluetoothStateAsync(!enableAirplane);
        WifiEnabled = wifiState;
        BluetoothEnabled = btState;
        ControlFeedback = enableAirplane ? "Modo Avião ativado (rádios desligados)" : "Modo Avião desativado";
    }

    [RelayCommand]
    public async Task ToggleHotspotAsync()
    {
        var (_, state, msg) = await _systemControl.SetHotspotStateAsync(!HotspotEnabled);
        HotspotEnabled = state;
        ControlFeedback = msg;
    }

    [RelayCommand]
    public void LockWorkstation() => _systemControl.LockScreen();

    [RelayCommand]
    public void CaptureScreen() => _systemControl.OpenScreenClip();

    [RelayCommand]
    public void OpenSettings() => OpenSettingsRequested?.Invoke();

    [RelayCommand]
    public void ToggleControlCenter() => ToggleControlCenterRequested?.Invoke();

    [RelayCommand]
    public void ToggleSearch() => ToggleSearchRequested?.Invoke();

    [RelayCommand]
    public void OpenAi() => OpenAiRequested?.Invoke(null);
}


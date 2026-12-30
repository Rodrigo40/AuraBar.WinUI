using AuraBar.WinUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace AuraBar.WinUI.Core.Interfaces;

public interface ISettingsService
{
    AppSettings Current { get; }
    string SettingsFilePath { get; }
    event Action<AppSettings>? SettingsChanged;

    void Load();
    void Save(bool notify = true);
    void Update(Action<AppSettings> mutate, bool notify = true);
    void SetApiKey(string plainKey);
    string GetApiKey();
}

public interface IWindowManagerService
{
    IntPtr MainHwnd { get; }
    double CurrentDpiScale { get; }

    void InitializeMainWindow(Window window);
    void ConfigurePopupWindow(Window window, int widthDip, int heightDip, bool alwaysOnTop = true);
    void ApplyBarLayout(AppSettings settings);
    void ApplyBackdrop(Window window, BackdropKind backdrop, bool isLightTheme);
    void PositionPopupNearMainBar(Window popupWindow, int popupWidthDip, int popupHeightDip);
    void SetAutoHidden(bool hidden, AppSettings settings);
    bool IsForegroundAppMaximizedOnBarMonitor(AppSettings settings);
    bool IsCursorAtBarEdge(AppSettings settings);
    void SetBarMaximizedHidden(bool hidden, AppSettings settings);
    void BeginManualDrag(Window window, Action<double, double>? onMoved, Action<double, double>? onCompleted);
    void ContinueManualDrag(Window window, Action<double, double>? onMoved);
    void EndManualDrag(Action<double, double>? onCompleted);
    void RegisterOrUpdateAppBar(AppSettings settings);
    void UnregisterAppBar();
    IReadOnlyList<MonitorDescriptor> GetMonitors();
    void Shutdown();
}

public interface ISystemControlService
{
    SystemControlState ReadQuickState();
    Task<SystemControlState> ReadFullStateAsync();
    SystemStatsSnapshot ReadSystemStats();
    float ReadAudioPeakLevel();

    bool ToggleMicrophoneMute(out bool nowMuted);
    bool SetMicrophoneVolume(double percent);
    bool ToggleMasterMute(out bool nowMuted);
    bool SetMasterVolume(double percent);

    bool IsDarkModeEnabled();
    bool ToggleDarkMode(out bool nowDark);
    bool SetDarkMode(bool dark);

    bool ToggleCameraAccess(out bool nowAllowed);
    bool ToggleLocationAccess(out bool nowAllowed);

    Task<(bool Success, bool NewState, string Message)> SetWifiStateAsync(bool enable);
    Task<(bool Success, bool NewState, string Message)> SetBluetoothStateAsync(bool enable);
    Task<(bool Success, bool NewState, string Message)> SetHotspotStateAsync(bool enable);

    void LockScreen();
    void OpenScreenClip();
    void OpenWindowsSettings(string page = "");
    bool LaunchTarget(string target, string arguments = "", string workingDir = "");
    bool IsProcessRunning(string processName);
    void SetStartWithWindows(bool enable);
}

public interface IAiClientService
{
    Task<AiResponse> SendChatAsync(IReadOnlyList<ChatMessageItem> history, CancellationToken ct = default);
    Task<AiResponse> SendVisionPromptAsync(byte[] pngBytes, string prompt, CancellationToken ct = default);
}

public interface ISearchService
{
    event Action<string>? AskAiRequested;
    event Action? OpenSettingsRequested;
    event Action? ToggleControlCenterRequested;
    event Action? IndexUpdated;

    void EnsureIndexedAsync();
    IReadOnlyList<SearchResultItem> Search(string query, SearchCategory category = SearchCategory.All);
    IReadOnlyList<(string Name, string Path)> GetDiscoveredApps();
    bool IsPinned(string targetPath, string? name = null);
    bool TogglePinApp(string name, string targetPath, string iconGlyph = "\uE71D", string accentHex = "#38BDF8");
    void OpenContainingFolder(string filePath);
    void Execute(SearchResultItem item);
}

public interface IIconService
{
    ImageSource? GetIcon(string targetPath, bool useRealIcon);
    void ClearCache();
}

public interface IThemeService
{
    ThemeProfile ActiveTheme { get; }
    event Action<ThemeProfile>? ThemeApplied;

    void Apply(AppSettings settings);
    Windows.UI.Color ParseColor(string hex, Windows.UI.Color fallback);
}


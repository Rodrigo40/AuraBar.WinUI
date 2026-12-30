using System.Collections.ObjectModel;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuraBar.WinUI.ViewModels;

public sealed partial class ReorderableBarModuleItem : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    [ObservableProperty] private bool _isEnabled = true;
}

public sealed partial class ReorderableQuickActionItem : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Glyph { get; init; } = "\uE71D";
    [ObservableProperty] private bool _isEnabled;
}

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IWindowManagerService _windowManager;
    private readonly ISystemControlService _systemControl;
    private readonly IThemeService _themeService;
    private bool _loading;

    public IReadOnlyList<ThemeProfile> ThemePresets => ThemeProfile.Presets;
    public IReadOnlyList<AiProviderPreset> AiPresets => AiProviderPreset.Presets;
    public ObservableCollection<MonitorDescriptor> Monitors { get; } = [];
    public ObservableCollection<PinnedApp> PinnedApps { get; } = [];
    public ObservableCollection<ReorderableBarModuleItem> BarModules { get; } = [];
    public ObservableCollection<ReorderableQuickActionItem> QuickActions { get; } = [];
    public ObservableCollection<ReorderableQuickActionItem> ControlCenterTiles { get; } = [];
    public ObservableCollection<ControlCenterCustomTile> ControlCenterCustomTiles { get; } = [];

    // Geral
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private bool _hideWhenAppMaximized;
    [ObservableProperty] private bool _revealOnEdgeWhenMaximized;
    [ObservableProperty] private bool _notifyUsbDevices;
    [ObservableProperty] private bool _notifyUsbPlaySound;
    [ObservableProperty] private double _usbNotificationSeconds;
    [ObservableProperty] private bool _startWithWindows;
    [ObservableProperty] private bool _showDock;
    [ObservableProperty] private bool _showMarquee;
    [ObservableProperty] private bool _showQuickToggles;
    [ObservableProperty] private bool _showSearchButton;
    [ObservableProperty] private bool _showAiButton;
    [ObservableProperty] private bool _showSystemStats;
    [ObservableProperty] private bool _showClock;
    [ObservableProperty] private bool _showDateInClock;
    [ObservableProperty] private bool _showSeconds;

    // Layout, Contornos, Espaçamento & Tema de Ícones
    [ObservableProperty] private int _selectedBarBorderStyleIndex;
    [ObservableProperty] private int _selectedIconContainerStyleIndex;
    [ObservableProperty] private int _selectedIconVisualTypeIndex;
    [ObservableProperty] private int _selectedIconColorThemeIndex;
    [ObservableProperty] private string _customIconColorHex = "#C4B5FD";
    [ObservableProperty] private double _iconSpacing;
    [ObservableProperty] private double _barSectionSpacing;
    [ObservableProperty] private double _iconCornerRadius;
    [ObservableProperty] private double _iconBorderThickness;
    [ObservableProperty] private double _iconBackgroundOpacity;

    // Posição & Monitores
    [ObservableProperty] private int _selectedPositionIndex;
    [ObservableProperty] private int _selectedMonitorIndex;
    [ObservableProperty] private bool _isPositionLocked;
    [ObservableProperty] private double _floatingX;
    [ObservableProperty] private double _floatingY;
    [ObservableProperty] private double _barThickness;
    [ObservableProperty] private double _barLengthPercent;
    [ObservableProperty] private double _edgeMargin;
    [ObservableProperty] private bool _reserveAppBarSpace;
    [ObservableProperty] private bool _autoHide;

    // Temas, Glass & Neon
    [ObservableProperty] private string _selectedThemeId = "liquid-glass";
    [ObservableProperty] private int _selectedBackdropIndex;
    [ObservableProperty] private double _cornerRadius;
    [ObservableProperty] private double _surfaceOpacity;
    [ObservableProperty] private bool _showSpecularSheen;
    [ObservableProperty] private string _borderPrimaryHex = "#00E5FF";
    [ObservableProperty] private string _borderSecondaryHex = "#A855F7";
    [ObservableProperty] private string _borderTertiaryHex = "#EC4899";
    [ObservableProperty] private double _borderThickness;
    [ObservableProperty] private double _borderOpacity;
    [ObservableProperty] private int _selectedNeonModeIndex;
    [ObservableProperty] private double _neonSpeed;
    [ObservableProperty] private double _neonIntensity;
    [ObservableProperty] private double _borderGlowSpread;
    [ObservableProperty] private double _borderInnerRimOpacity;
    [ObservableProperty] private bool _borderShowOuterShadow;
    [ObservableProperty] private double _borderShadowOpacity;

    // Animações & Efeitos Gerais do Menu
    [ObservableProperty] private int _selectedMenuOpenAnimIndex;
    [ObservableProperty] private double _menuAnimationSpeed;
    [ObservableProperty] private int _selectedMenuHoverEffectIndex;
    [ObservableProperty] private double _menuHoverScale;
    [ObservableProperty] private int _selectedMenuClickEffectIndex;
    [ObservableProperty] private int _selectedInlineTrayAnimIndex;
    [ObservableProperty] private bool _enableMouseSpotlight;
    [ObservableProperty] private bool _enableAmbientAurora;
    [ObservableProperty] private double _ambientAuroraOpacity;
    [ObservableProperty] private bool _enablePopupAnimations;

    // Central de Ações
    [ObservableProperty] private int _controlCenterColumns;
    [ObservableProperty] private double _controlCenterWidth;
    [ObservableProperty] private int _selectedControlCenterTileStyleIndex;
    [ObservableProperty] private bool _controlCenterShowAudioSliders;
    [ObservableProperty] private bool _controlCenterShowMediaCard;
    [ObservableProperty] private bool _controlCenterShowSystemFooter;
    [ObservableProperty] private string _newCcTileLabel = string.Empty;
    [ObservableProperty] private string _newCcTilePath = string.Empty;
    [ObservableProperty] private string _newCcTileGlyph = "\uE71D";
    [ObservableProperty] private string _newCcTileAccent = "#C4B5FD";

    // Dock
    [ObservableProperty] private bool _collapseAppsToDrawer;
    [ObservableProperty] private bool _autoExpandBarForApps;
    [ObservableProperty] private double _maxVisibleDockApps;
    [ObservableProperty] private bool _enableDockMagnification;
    [ObservableProperty] private double _baseIconSize;
    [ObservableProperty] private double _maxMagnificationScale;
    [ObservableProperty] private double _magnificationRadius;
    [ObservableProperty] private bool _enableLaunchBounce;
    [ObservableProperty] private bool _showRunningIndicators;
    [ObservableProperty] private string _newAppName = string.Empty;
    [ObservableProperty] private string _newAppPath = string.Empty;

    // Robô Minimizado
    [ObservableProperty] private bool _mascotEnabled;
    [ObservableProperty] private bool _mascotSoundEnabled;
    [ObservableProperty] private int _selectedMascotSoundPackIndex;
    [ObservableProperty] private double _mascotDiameter;
    [ObservableProperty] private int _selectedMascotFaceIndex;
    [ObservableProperty] private int _selectedMascotIdleAnimIndex;
    [ObservableProperty] private bool _mascotFollowMouse;
    [ObservableProperty] private bool _mascotBlinkEnabled;
    [ObservableProperty] private bool _mascotNeonRingEnabled;
    [ObservableProperty] private double _mascotGlowIntensity;
    [ObservableProperty] private double _mascotGlassSheenOpacity;
    [ObservableProperty] private double _mascotRingThickness;
    [ObservableProperty] private double _mascotRingOpacity;
    [ObservableProperty] private double _mascotInnerRimOpacity;
    [ObservableProperty] private bool _mascotShadowEnabled;
    [ObservableProperty] private double _mascotShadowOpacity;
    [ObservableProperty] private double _mascotShadowSpread;
    [ObservableProperty] private string _mascotBodyColorHex = "#E2E8F0";
    [ObservableProperty] private string _mascotVisorColorHex = "#0F172A";
    [ObservableProperty] private string _mascotEyeColorHex = "#00E5FF";
    [ObservableProperty] private string _mascotAccentColorHex = "#A855F7";
    [ObservableProperty] private string _mascotCheekColorHex = "#EC4899";
    [ObservableProperty] private bool _mascotReactToMusic;
    [ObservableProperty] private int _selectedMascotMusicMotionIndex;
    [ObservableProperty] private int _selectedMascotMusicEffectIndex;
    [ObservableProperty] private double _mascotMusicSensitivity;
    [ObservableProperty] private bool _mascotMusicHeadphones;
    [ObservableProperty] private bool _mascotReactOnMouseClick;
    [ObservableProperty] private int _selectedMascotMouseClickActionIndex;
    [ObservableProperty] private bool _mascotReactOnFileSelected;
    [ObservableProperty] private int _selectedMascotFileSelectedActionIndex;
    [ObservableProperty] private bool _mascotReactOnFileCopying;
    [ObservableProperty] private int _selectedMascotFileCopyingActionIndex;
    [ObservableProperty] private bool _mascotReactOnCopyFinished;
    [ObservableProperty] private int _selectedMascotCopyFinishedActionIndex;

    // Mídia & Player Global
    [ObservableProperty] private bool _showMediaModuleOnBar;
    [ObservableProperty] private bool _showMediaOnlyWhenPlaying;
    [ObservableProperty] private bool _showMediaControlButtons;
    [ObservableProperty] private bool _showMediaArtist;
    [ObservableProperty] private double _mediaMaxTitleWidth;

    // Teclas de Atalho Globais
    [ObservableProperty] private bool _enableGlobalHotkeys;
    [ObservableProperty] private bool _hotkeySearchEnabled;
    [ObservableProperty] private string _hotkeySearch = "Alt+Space";
    [ObservableProperty] private bool _hotkeyAiEnabled;
    [ObservableProperty] private string _hotkeyAi = "Ctrl+Alt+I";
    [ObservableProperty] private bool _hotkeyAppDrawerEnabled;
    [ObservableProperty] private string _hotkeyAppDrawer = "Alt+G";
    [ObservableProperty] private bool _hotkeyControlCenterEnabled;
    [ObservableProperty] private string _hotkeyControlCenter = "Ctrl+Alt+C";
    [ObservableProperty] private bool _hotkeyToggleMinimizeEnabled;
    [ObservableProperty] private string _hotkeyToggleMinimize = "Ctrl+Alt+M";
    [ObservableProperty] private bool _hotkeySettingsEnabled;
    [ObservableProperty] private string _hotkeySettings = "Ctrl+Alt+S";
    [ObservableProperty] private bool _hotkeyMediaPlayPauseEnabled;
    [ObservableProperty] private string _hotkeyMediaPlayPause = "Ctrl+Alt+P";
    [ObservableProperty] private bool _hotkeyToggleDarkModeEnabled;
    [ObservableProperty] private string _hotkeyToggleDarkMode = "Ctrl+Alt+D";
    [ObservableProperty] private bool _hotkeyToggleMicEnabled;
    [ObservableProperty] private string _hotkeyToggleMic = "Ctrl+Alt+K";
    [ObservableProperty] private bool _hotkeyScreenshotEnabled;
    [ObservableProperty] private string _hotkeyScreenshot = "Ctrl+Alt+X";
    [ObservableProperty] private bool _hotkeyClipboardEnabled;
    [ObservableProperty] private string _hotkeyClipboard = "Ctrl+Alt+V";
    [ObservableProperty] private bool _hotkeyTimerEnabled;
    [ObservableProperty] private string _hotkeyTimer = "Ctrl+Alt+T";
    [ObservableProperty] private bool _hotkeyScreenSelectEnabled;
    [ObservableProperty] private string _hotkeyScreenSelect = "Ctrl+Alt+R";
    [ObservableProperty] private bool _hotkeyReadScreenEnabled;
    [ObservableProperty] private string _hotkeyReadScreen = "Ctrl+Alt+L";
    [ObservableProperty] private bool _hotkeyVoiceCommandEnabled;
    [ObservableProperty] private string _hotkeyVoiceCommand = "Ctrl+Alt+F";

    // Voz Natural & Leitor de Ecrã
    [ObservableProperty] private string _voiceNameId = string.Empty;
    [ObservableProperty] private double _voiceSpeakingRate = 1.05;
    [ObservableProperty] private double _voiceVolume = 0.95;
    [ObservableProperty] private bool _voiceSpeakReplies = true;
    [ObservableProperty] private bool _voiceAutoSpeakAiGuess = true;

    // Marquee
    [ObservableProperty] private bool _marqueeOnlyMode;
    [ObservableProperty] private int _selectedMarqueePlacementIndex;
    [ObservableProperty] private string _marqueeLinesText = string.Empty;
    [ObservableProperty] private int _selectedMarqueeDirectionIndex;
    [ObservableProperty] private double _marqueeSpeed;
    [ObservableProperty] private string _marqueeFontFamily = "Segoe UI Variable Text";
    [ObservableProperty] private double _marqueeFontSize;
    [ObservableProperty] private string _marqueeTextColorHex = string.Empty;
    [ObservableProperty] private double _marqueeBackgroundOpacity;
    [ObservableProperty] private string _marqueeSeparator = "   ✦   ";
    [ObservableProperty] private bool _marqueePauseOnHover;
    [ObservableProperty] private bool _marqueeIncludeSystemStats;
    [ObservableProperty] private bool _marqueePaused;

    // IA & Busca
    [ObservableProperty] private int _selectedAiPresetIndex;
    [ObservableProperty] private string _aiBaseUrl = string.Empty;
    [ObservableProperty] private string _aiModel = string.Empty;
    [ObservableProperty] private string _aiApiKeyInput = string.Empty;
    [ObservableProperty] private string _aiSystemPrompt = string.Empty;
    [ObservableProperty] private double _aiTemperature;
    [ObservableProperty] private int _aiMaxTokens;
    [ObservableProperty] private string _webSearchTemplate = string.Empty;
    [ObservableProperty] private string _statusBanner = string.Empty;

    public SettingsViewModel(
        ISettingsService settings,
        IWindowManagerService windowManager,
        ISystemControlService systemControl,
        IThemeService themeService)
    {
        _settings = settings;
        _windowManager = windowManager;
        _systemControl = systemControl;
        _themeService = themeService;
        LoadFromCurrent();
    }

    public void LoadFromCurrent()
    {
        _loading = true;
        try
        {
            var cfg = _settings.Current;

            Monitors.Clear();
            foreach (var m in _windowManager.GetMonitors())
                Monitors.Add(m);

            PinnedApps.Clear();
            foreach (var app in cfg.PinnedApps)
                PinnedApps.Add(app);

            AlwaysOnTop = cfg.AlwaysOnTop;
            HideWhenAppMaximized = cfg.HideWhenAppMaximized;
            RevealOnEdgeWhenMaximized = cfg.RevealOnEdgeWhenMaximized;
            NotifyUsbDevices = cfg.NotifyUsbDevices;
            NotifyUsbPlaySound = cfg.NotifyUsbPlaySound;
            UsbNotificationSeconds = cfg.UsbNotificationSeconds;
            StartWithWindows = cfg.StartWithWindows;
            ShowDock = cfg.ShowDock;
            ShowMarquee = cfg.ShowMarquee;
            ShowQuickToggles = cfg.ShowQuickToggles;
            ShowSearchButton = cfg.ShowSearchButton;
            ShowAiButton = cfg.ShowAiButton;
            ShowSystemStats = cfg.ShowSystemStats;
            ShowClock = cfg.ShowClock;
            ShowDateInClock = cfg.ShowDateInClock;
            ShowSeconds = cfg.ShowSeconds;

            SelectedBarBorderStyleIndex = (int)cfg.BarBorderStyle;
            SelectedIconContainerStyleIndex = (int)cfg.IconContainerStyle;
            SelectedIconVisualTypeIndex = (int)cfg.IconVisualType;
            SelectedIconColorThemeIndex = (int)cfg.IconColorTheme;
            CustomIconColorHex = cfg.CustomIconColorHex;
            IconSpacing = cfg.IconSpacing;
            BarSectionSpacing = cfg.BarSectionSpacing;
            IconCornerRadius = cfg.IconCornerRadius;
            IconBorderThickness = cfg.IconBorderThickness;
            IconBackgroundOpacity = cfg.IconBackgroundOpacity;

            LoadReorderableCollections(cfg);

            SelectedPositionIndex = (int)cfg.Position;
            SelectedMonitorIndex = Math.Clamp(cfg.MonitorIndex, 0, Math.Max(0, Monitors.Count - 1));
            IsPositionLocked = cfg.IsPositionLocked;
            FloatingX = cfg.FloatingX;
            FloatingY = cfg.FloatingY;
            BarThickness = cfg.BarThickness;
            BarLengthPercent = Math.Round(cfg.BarLengthRatio * 100);
            EdgeMargin = cfg.EdgeMargin;
            ReserveAppBarSpace = cfg.ReserveAppBarSpace;
            AutoHide = cfg.AutoHide;

            SelectedThemeId = cfg.ThemeId;
            SelectedBackdropIndex = (int)cfg.Backdrop;
            CornerRadius = cfg.CornerRadius;
            SurfaceOpacity = cfg.SurfaceOpacity;
            ShowSpecularSheen = cfg.ShowSpecularSheen;
            BorderPrimaryHex = cfg.BorderPrimaryHex;
            BorderSecondaryHex = cfg.BorderSecondaryHex;
            BorderTertiaryHex = cfg.BorderTertiaryHex;
            BorderThickness = cfg.BorderThickness;
            BorderOpacity = cfg.BorderOpacity;
            SelectedNeonModeIndex = (int)cfg.NeonMode;
            NeonSpeed = cfg.NeonSpeed;
            NeonIntensity = cfg.NeonIntensity;
            BorderGlowSpread = cfg.BorderGlowSpread;
            BorderInnerRimOpacity = cfg.BorderInnerRimOpacity;
            BorderShowOuterShadow = cfg.BorderShowOuterShadow;
            BorderShadowOpacity = cfg.BorderShadowOpacity;

            SelectedMenuOpenAnimIndex = (int)cfg.MenuOpenAnimation;
            MenuAnimationSpeed = cfg.MenuAnimationSpeed;
            SelectedMenuHoverEffectIndex = (int)cfg.MenuHoverEffect;
            MenuHoverScale = cfg.MenuHoverScale;
            SelectedMenuClickEffectIndex = (int)cfg.MenuClickEffect;
            SelectedInlineTrayAnimIndex = (int)cfg.InlineTrayAnimation;
            EnableMouseSpotlight = cfg.EnableMouseSpotlight;
            EnableAmbientAurora = cfg.EnableAmbientAurora;
            AmbientAuroraOpacity = cfg.AmbientAuroraOpacity;
            EnablePopupAnimations = cfg.EnablePopupAnimations;

            ControlCenterColumns = Math.Clamp(cfg.ControlCenterColumns, 2, 4);
            ControlCenterWidth = Math.Clamp(cfg.ControlCenterWidth, 380, 640);
            SelectedControlCenterTileStyleIndex = (int)cfg.ControlCenterTileStyle;
            ControlCenterShowAudioSliders = cfg.ControlCenterShowAudioSliders;
            ControlCenterShowMediaCard = cfg.ControlCenterShowMediaCard;
            ControlCenterShowSystemFooter = cfg.ControlCenterShowSystemFooter;

            CollapseAppsToDrawer = cfg.CollapseAppsToDrawer;
            AutoExpandBarForApps = cfg.AutoExpandBarForApps;
            MaxVisibleDockApps = cfg.MaxVisibleDockApps;
            EnableDockMagnification = cfg.EnableDockMagnification;
            BaseIconSize = cfg.BaseIconSize;
            MaxMagnificationScale = cfg.MaxMagnificationScale;
            MagnificationRadius = cfg.MagnificationRadius;
            EnableLaunchBounce = cfg.EnableLaunchBounce;
            ShowRunningIndicators = cfg.ShowRunningIndicators;

            MascotEnabled = cfg.MascotEnabled;
            MascotSoundEnabled = cfg.MascotSoundEnabled;
            SelectedMascotSoundPackIndex = (int)cfg.MascotSoundPack;
            MascotDiameter = cfg.MascotDiameter;
            SelectedMascotFaceIndex = (int)cfg.MascotFaceStyle;
            SelectedMascotIdleAnimIndex = (int)cfg.MascotIdleAnimation;
            MascotFollowMouse = cfg.MascotFollowMouse;
            MascotBlinkEnabled = cfg.MascotBlinkEnabled;
            MascotNeonRingEnabled = cfg.MascotNeonRingEnabled;
            MascotGlowIntensity = cfg.MascotGlowIntensity;
            MascotGlassSheenOpacity = cfg.MascotGlassSheenOpacity;
            MascotRingThickness = cfg.MascotRingThickness;
            MascotRingOpacity = cfg.MascotRingOpacity;
            MascotInnerRimOpacity = cfg.MascotInnerRimOpacity;
            MascotShadowEnabled = cfg.MascotShadowEnabled;
            MascotShadowOpacity = cfg.MascotShadowOpacity;
            MascotShadowSpread = cfg.MascotShadowSpread;
            MascotBodyColorHex = cfg.MascotBodyColorHex;
            MascotVisorColorHex = cfg.MascotVisorColorHex;
            MascotEyeColorHex = cfg.MascotEyeColorHex;
            MascotAccentColorHex = cfg.MascotAccentColorHex;
            MascotCheekColorHex = cfg.MascotCheekColorHex;
            MascotReactToMusic = cfg.MascotReactToMusic;
            SelectedMascotMusicMotionIndex = (int)cfg.MascotMusicMotion;
            SelectedMascotMusicEffectIndex = (int)cfg.MascotMusicEffect;
            MascotMusicSensitivity = cfg.MascotMusicSensitivity;
            MascotMusicHeadphones = cfg.MascotMusicHeadphones;
            MascotReactOnMouseClick = cfg.MascotReactOnMouseClick;
            SelectedMascotMouseClickActionIndex = (int)cfg.MascotMouseClickAction;
            MascotReactOnFileSelected = cfg.MascotReactOnFileSelected;
            SelectedMascotFileSelectedActionIndex = (int)cfg.MascotFileSelectedAction;
            MascotReactOnFileCopying = cfg.MascotReactOnFileCopying;
            SelectedMascotFileCopyingActionIndex = (int)cfg.MascotFileCopyingAction;
            MascotReactOnCopyFinished = cfg.MascotReactOnCopyFinished;
            SelectedMascotCopyFinishedActionIndex = (int)cfg.MascotCopyFinishedAction;

            ShowMediaModuleOnBar = cfg.ShowMediaModuleOnBar;
            ShowMediaOnlyWhenPlaying = cfg.ShowMediaOnlyWhenPlaying;
            ShowMediaControlButtons = cfg.ShowMediaControlButtons;
            ShowMediaArtist = cfg.ShowMediaArtist;
            MediaMaxTitleWidth = cfg.MediaMaxTitleWidth;

            EnableGlobalHotkeys = cfg.EnableGlobalHotkeys;
            HotkeySearchEnabled = cfg.HotkeySearchEnabled;
            HotkeySearch = cfg.HotkeySearch;
            HotkeyAiEnabled = cfg.HotkeyAiEnabled;
            HotkeyAi = cfg.HotkeyAi;
            HotkeyAppDrawerEnabled = cfg.HotkeyAppDrawerEnabled;
            HotkeyAppDrawer = cfg.HotkeyAppDrawer;
            HotkeyControlCenterEnabled = cfg.HotkeyControlCenterEnabled;
            HotkeyControlCenter = cfg.HotkeyControlCenter;
            HotkeyToggleMinimizeEnabled = cfg.HotkeyToggleMinimizeEnabled;
            HotkeyToggleMinimize = cfg.HotkeyToggleMinimize;
            HotkeySettingsEnabled = cfg.HotkeySettingsEnabled;
            HotkeySettings = cfg.HotkeySettings;
            HotkeyMediaPlayPauseEnabled = cfg.HotkeyMediaPlayPauseEnabled;
            HotkeyMediaPlayPause = cfg.HotkeyMediaPlayPause;
            HotkeyToggleDarkModeEnabled = cfg.HotkeyToggleDarkModeEnabled;
            HotkeyToggleDarkMode = cfg.HotkeyToggleDarkMode;
            HotkeyToggleMicEnabled = cfg.HotkeyToggleMicEnabled;
            HotkeyToggleMic = cfg.HotkeyToggleMic;
            HotkeyScreenshotEnabled = cfg.HotkeyScreenshotEnabled;
            HotkeyScreenshot = cfg.HotkeyScreenshot;
            HotkeyClipboardEnabled = cfg.HotkeyClipboardEnabled;
            HotkeyClipboard = cfg.HotkeyClipboard;
            HotkeyTimerEnabled = cfg.HotkeyTimerEnabled;
            HotkeyTimer = cfg.HotkeyTimer;
            HotkeyScreenSelectEnabled = cfg.HotkeyScreenSelectEnabled;
            HotkeyScreenSelect = cfg.HotkeyScreenSelect;
            HotkeyReadScreenEnabled = cfg.HotkeyReadScreenEnabled;
            HotkeyReadScreen = cfg.HotkeyReadScreen;
            HotkeyVoiceCommandEnabled = cfg.HotkeyVoiceCommandEnabled;
            HotkeyVoiceCommand = cfg.HotkeyVoiceCommand;

            VoiceNameId = cfg.VoiceNameId;
            VoiceSpeakingRate = cfg.VoiceSpeakingRate;
            VoiceVolume = cfg.VoiceVolume;
            VoiceSpeakReplies = cfg.VoiceSpeakReplies;
            VoiceAutoSpeakAiGuess = cfg.VoiceAutoSpeakAiGuess;

            MarqueeOnlyMode = cfg.MarqueeOnlyMode;
            SelectedMarqueePlacementIndex = (int)cfg.MarqueePlacement;
            MarqueeLinesText = string.Join(Environment.NewLine, cfg.MarqueeMessages);
            SelectedMarqueeDirectionIndex = (int)cfg.MarqueeDirection;
            MarqueeSpeed = cfg.MarqueeSpeedPxPerSec;
            MarqueeFontFamily = cfg.MarqueeFontFamily;
            MarqueeFontSize = cfg.MarqueeFontSize;
            MarqueeTextColorHex = cfg.MarqueeTextColorHex;
            MarqueeBackgroundOpacity = cfg.MarqueeBackgroundOpacity;
            MarqueeSeparator = cfg.MarqueeSeparator;
            MarqueePauseOnHover = cfg.MarqueePauseOnHover;
            MarqueeIncludeSystemStats = cfg.MarqueeIncludeSystemStats;
            MarqueePaused = cfg.MarqueePaused;

            SelectedAiPresetIndex = Math.Max(0, AiPresets.ToList().FindIndex(p => p.Id == cfg.AiProviderPresetId));
            AiBaseUrl = cfg.AiBaseUrl;
            AiModel = cfg.AiModel;
            AiApiKeyInput = _settings.GetApiKey();
            AiSystemPrompt = cfg.AiSystemPrompt;
            AiTemperature = cfg.AiTemperature;
            AiMaxTokens = cfg.AiMaxTokens;
            WebSearchTemplate = cfg.WebSearchUrlTemplate;
        }
        finally
        {
            _loading = false;
        }
    }

    [RelayCommand]
    public void ApplyThemePreset(string? themeId)
    {
        if (string.IsNullOrWhiteSpace(themeId)) return;
        var profile = ThemeProfile.GetById(themeId);
        _loading = true;
        SelectedThemeId = profile.Id;
        SelectedBackdropIndex = (int)profile.RecommendedBackdrop;
        CornerRadius = profile.RecommendedCornerRadius;
        BorderPrimaryHex = profile.BorderPrimaryHex;
        BorderSecondaryHex = profile.BorderSecondaryHex;
        BorderTertiaryHex = profile.BorderTertiaryHex;
        SelectedNeonModeIndex = (int)profile.DefaultNeonMode;
        _loading = false;

        SaveAll();
        StatusBanner = $"Tema \"{profile.Name}\" aplicado com sucesso!";
    }

    partial void OnSelectedAiPresetIndexChanged(int value)
    {
        if (_loading || value < 0 || value >= AiPresets.Count) return;
        var preset = AiPresets[value];
        AiBaseUrl = preset.DefaultBaseUrl;
        AiModel = preset.DefaultModel;
    }

    [RelayCommand]
    public void AddPinnedApp()
    {
        if (string.IsNullOrWhiteSpace(NewAppPath)) return;
        string name = string.IsNullOrWhiteSpace(NewAppName)
            ? Path.GetFileNameWithoutExtension(NewAppPath)
            : NewAppName.Trim();

        var item = new PinnedApp
        {
            Name = string.IsNullOrWhiteSpace(name) ? "App" : name,
            TargetPath = NewAppPath.Trim(),
            IconGlyph = "\uE71D",
            AccentHex = "#38BDF8",
            UseRealIcon = true,
            ProcessName = Path.GetFileNameWithoutExtension(NewAppPath.Trim())
        };

        PinnedApps.Add(item);
        NewAppName = string.Empty;
        NewAppPath = string.Empty;
        SaveAll();
        StatusBanner = $"\"{item.Name}\" fixado na Dock.";
    }

    [RelayCommand]
    public void RemovePinnedApp(PinnedApp? app)
    {
        if (app == null) return;
        PinnedApps.Remove(app);
        SaveAll();
        StatusBanner = $"\"{app.Name}\" removido da Dock.";
    }

    [RelayCommand]
    public void SaveAll()
    {
        if (_loading) return;

        var preset = AiPresets[Math.Clamp(SelectedAiPresetIndex, 0, AiPresets.Count - 1)];

        _settings.Update(cfg =>
        {
            cfg.AlwaysOnTop = AlwaysOnTop;
            cfg.HideWhenAppMaximized = HideWhenAppMaximized;
            cfg.RevealOnEdgeWhenMaximized = RevealOnEdgeWhenMaximized;
            cfg.NotifyUsbDevices = NotifyUsbDevices;
            cfg.NotifyUsbPlaySound = NotifyUsbPlaySound;
            cfg.UsbNotificationSeconds = Math.Clamp(UsbNotificationSeconds, 2.0, 12.0);
            cfg.StartWithWindows = StartWithWindows;
            cfg.ShowDock = ShowDock;
            cfg.ShowMarquee = ShowMarquee;
            cfg.ShowQuickToggles = ShowQuickToggles;
            cfg.ShowSearchButton = ShowSearchButton;
            cfg.ShowAiButton = ShowAiButton;
            cfg.ShowSystemStats = ShowSystemStats;
            cfg.ShowClock = ShowClock;
            cfg.ShowDateInClock = ShowDateInClock;
            cfg.ShowSeconds = ShowSeconds;

            cfg.BarBorderStyle = (BarBorderStyle)Math.Clamp(SelectedBarBorderStyleIndex, 0, 7);
            cfg.IconContainerStyle = (IconContainerStyle)Math.Clamp(SelectedIconContainerStyleIndex, 0, 4);
            cfg.IconVisualType = (IconVisualType)Math.Clamp(SelectedIconVisualTypeIndex, 0, 2);
            cfg.IconColorTheme = (IconColorTheme)Math.Clamp(SelectedIconColorThemeIndex, 0, 7);
            cfg.CustomIconColorHex = CustomIconColorHex.Trim();
            cfg.IconSpacing = Math.Clamp(IconSpacing, 2, 22);
            cfg.BarSectionSpacing = Math.Clamp(BarSectionSpacing, 2, 24);
            cfg.IconCornerRadius = Math.Clamp(IconCornerRadius, 0, 20);
            cfg.IconBorderThickness = Math.Clamp(IconBorderThickness, 0.0, 2.5);
            cfg.IconBackgroundOpacity = Math.Clamp(IconBackgroundOpacity, 0.0, 0.55);

            // Salva ordem e visibilidade de todos os módulos da barra
            if (BarModules.Count > 0)
            {
                cfg.BarModuleOrder = BarModules.Select(m => m.Id).ToList();
                foreach (var mod in BarModules)
                {
                    switch (mod.Id)
                    {
                        case "leftactions": cfg.ShowLeftQuickActions = mod.IsEnabled; break;
                        case "power": cfg.ShowPowerButton = mod.IsEnabled; break;
                        case "drag": cfg.ShowDragHandle = mod.IsEnabled; break;
                        case "brand": cfg.ShowBrandButton = mod.IsEnabled; break;
                        case "drawer": cfg.ShowAppDrawerButton = mod.IsEnabled; break;
                        case "dock": cfg.ShowDock = mod.IsEnabled; break;
                        case "media": cfg.ShowMediaModuleOnBar = mod.IsEnabled; break;
                        case "marquee": cfg.ShowMarquee = mod.IsEnabled; break;
                        case "quickactions": cfg.ShowQuickToggles = mod.IsEnabled; break;
                        case "search": cfg.ShowSearchButton = mod.IsEnabled; break;
                        case "ai": cfg.ShowAiButton = mod.IsEnabled; break;
                        case "stats": cfg.ShowSystemStats = mod.IsEnabled; break;
                        case "clock": cfg.ShowClock = mod.IsEnabled; break;
                        case "controls": cfg.ShowBarControls = mod.IsEnabled; break;
                    }
                }
            }

            // Salva ícones de ações rápidas habilitados na ordem escolhida
            if (QuickActions.Count > 0)
            {
                cfg.QuickActionIds = QuickActions.Where(q => q.IsEnabled).Select(q => q.Id).ToList();
            }

            cfg.Position = (DockEdge)Math.Clamp(SelectedPositionIndex, 0, 4);
            cfg.MonitorIndex = Math.Max(0, SelectedMonitorIndex);
            cfg.IsPositionLocked = IsPositionLocked;
            cfg.FloatingX = FloatingX;
            cfg.FloatingY = FloatingY;
            cfg.BarThickness = Math.Clamp(BarThickness, 38, 86);
            cfg.BarLengthRatio = Math.Clamp(BarLengthPercent / 100.0, 0.45, 1.0);
            cfg.EdgeMargin = Math.Clamp(EdgeMargin, 0, 64);
            cfg.ReserveAppBarSpace = ReserveAppBarSpace;
            cfg.AutoHide = AutoHide;

            cfg.ThemeId = SelectedThemeId;
            cfg.Backdrop = (BackdropKind)Math.Clamp(SelectedBackdropIndex, 0, 3);
            cfg.CornerRadius = Math.Clamp(CornerRadius, 0, 32);
            cfg.SurfaceOpacity = Math.Clamp(SurfaceOpacity, 0.35, 1.0);
            cfg.ShowSpecularSheen = ShowSpecularSheen;
            cfg.BorderPrimaryHex = BorderPrimaryHex.Trim();
            cfg.BorderSecondaryHex = BorderSecondaryHex.Trim();
            cfg.BorderTertiaryHex = BorderTertiaryHex.Trim();
            cfg.BorderThickness = Math.Clamp(BorderThickness, 0.5, 6.0);
            cfg.BorderOpacity = Math.Clamp(BorderOpacity, 0.0, 1.0);
            cfg.NeonMode = (NeonAnimationMode)Math.Clamp(SelectedNeonModeIndex, 0, 8);
            cfg.NeonSpeed = Math.Clamp(NeonSpeed, 0.2, 4.0);
            cfg.NeonIntensity = Math.Clamp(NeonIntensity, 0.0, 1.5);
            cfg.BorderGlowSpread = Math.Clamp(BorderGlowSpread, 0.5, 3.0);
            cfg.BorderInnerRimOpacity = Math.Clamp(BorderInnerRimOpacity, 0.0, 1.0);
            cfg.BorderShowOuterShadow = BorderShowOuterShadow;
            cfg.BorderShadowOpacity = Math.Clamp(BorderShadowOpacity, 0.0, 1.0);

            cfg.MenuOpenAnimation = (MenuOpenAnimation)Math.Clamp(SelectedMenuOpenAnimIndex, 0, 4);
            cfg.MenuAnimationSpeed = Math.Clamp(MenuAnimationSpeed, 0.4, 2.0);
            cfg.MenuHoverEffect = (MenuHoverEffect)Math.Clamp(SelectedMenuHoverEffectIndex, 0, 4);
            cfg.MenuHoverScale = Math.Clamp(MenuHoverScale, 1.0, 1.35);
            cfg.MenuClickEffect = (MenuClickEffect)Math.Clamp(SelectedMenuClickEffectIndex, 0, 3);
            cfg.InlineTrayAnimation = (InlineTrayAnimation)Math.Clamp(SelectedInlineTrayAnimIndex, 0, 2);
            cfg.EnableMouseSpotlight = EnableMouseSpotlight;
            cfg.EnableAmbientAurora = EnableAmbientAurora;
            cfg.AmbientAuroraOpacity = Math.Clamp(AmbientAuroraOpacity, 0.0, 0.5);
            cfg.EnablePopupAnimations = EnablePopupAnimations;

            cfg.ControlCenterColumns = Math.Clamp(ControlCenterColumns, 2, 4);
            cfg.ControlCenterWidth = Math.Clamp(ControlCenterWidth, 380, 640);
            cfg.ControlCenterTileStyle = (ControlCenterTileStyle)Math.Clamp(SelectedControlCenterTileStyleIndex, 0, 2);
            cfg.ControlCenterShowAudioSliders = ControlCenterShowAudioSliders;
            cfg.ControlCenterShowMediaCard = ControlCenterShowMediaCard;
            cfg.ControlCenterShowSystemFooter = ControlCenterShowSystemFooter;
            if (ControlCenterTiles.Count > 0)
                cfg.ControlCenterTileIds = ControlCenterTiles.Where(t => t.IsEnabled).Select(t => t.Id).ToList();
            cfg.ControlCenterCustomTiles = ControlCenterCustomTiles.ToList();

            cfg.CollapseAppsToDrawer = CollapseAppsToDrawer;
            cfg.AutoExpandBarForApps = AutoExpandBarForApps;
            cfg.MaxVisibleDockApps = Math.Clamp((int)Math.Round(MaxVisibleDockApps), 3, 24);
            cfg.EnableDockMagnification = EnableDockMagnification;
            cfg.BaseIconSize = Math.Clamp(BaseIconSize, 24, 48);
            cfg.MaxMagnificationScale = Math.Clamp(MaxMagnificationScale, 1.0, 1.85);
            cfg.MagnificationRadius = Math.Clamp(MagnificationRadius, 60, 240);
            cfg.EnableLaunchBounce = EnableLaunchBounce;
            cfg.ShowRunningIndicators = ShowRunningIndicators;
            cfg.PinnedApps = PinnedApps.ToList();

            cfg.MascotEnabled = MascotEnabled;
            cfg.MascotSoundEnabled = MascotSoundEnabled;
            cfg.MascotSoundPack = (MascotSoundPack)Math.Clamp(SelectedMascotSoundPackIndex, 0, 11);
            cfg.MascotDiameter = Math.Clamp(MascotDiameter, 92, 170);
            cfg.MascotFaceStyle = (MascotFaceStyle)Math.Clamp(SelectedMascotFaceIndex, 0, 11);
            cfg.MascotIdleAnimation = (MascotAnimationStyle)Math.Clamp(SelectedMascotIdleAnimIndex, 0, 6);
            cfg.MascotFollowMouse = MascotFollowMouse;
            cfg.MascotBlinkEnabled = MascotBlinkEnabled;
            cfg.MascotNeonRingEnabled = MascotNeonRingEnabled;
            cfg.MascotGlowIntensity = Math.Clamp(MascotGlowIntensity, 0.0, 2.0);
            cfg.MascotGlassSheenOpacity = Math.Clamp(MascotGlassSheenOpacity, 0.0, 1.0);
            cfg.MascotRingThickness = Math.Clamp(MascotRingThickness, 0.5, 6.0);
            cfg.MascotRingOpacity = Math.Clamp(MascotRingOpacity, 0.0, 1.0);
            cfg.MascotInnerRimOpacity = Math.Clamp(MascotInnerRimOpacity, 0.0, 1.0);
            cfg.MascotShadowEnabled = MascotShadowEnabled;
            cfg.MascotShadowOpacity = Math.Clamp(MascotShadowOpacity, 0.0, 1.0);
            cfg.MascotShadowSpread = Math.Clamp(MascotShadowSpread, 0.4, 2.0);
            cfg.MascotBodyColorHex = MascotBodyColorHex.Trim();
            cfg.MascotVisorColorHex = MascotVisorColorHex.Trim();
            cfg.MascotEyeColorHex = MascotEyeColorHex.Trim();
            cfg.MascotAccentColorHex = MascotAccentColorHex.Trim();
            cfg.MascotCheekColorHex = MascotCheekColorHex.Trim();
            cfg.MascotReactToMusic = MascotReactToMusic;
            cfg.MascotMusicMotion = (MascotMusicMotionStyle)Math.Clamp(SelectedMascotMusicMotionIndex, 0, 5);
            cfg.MascotMusicEffect = (MascotMusicEffectStyle)Math.Clamp(SelectedMascotMusicEffectIndex, 0, 5);
            cfg.MascotMusicSensitivity = Math.Clamp(MascotMusicSensitivity, 0.5, 3.0);
            cfg.MascotMusicHeadphones = MascotMusicHeadphones;
            cfg.MascotReactOnMouseClick = MascotReactOnMouseClick;
            cfg.MascotMouseClickAction = (MascotReactionAction)Math.Clamp(SelectedMascotMouseClickActionIndex, 0, 9);
            cfg.MascotReactOnFileSelected = MascotReactOnFileSelected;
            cfg.MascotFileSelectedAction = (MascotReactionAction)Math.Clamp(SelectedMascotFileSelectedActionIndex, 0, 9);
            cfg.MascotReactOnFileCopying = MascotReactOnFileCopying;
            cfg.MascotFileCopyingAction = (MascotReactionAction)Math.Clamp(SelectedMascotFileCopyingActionIndex, 0, 9);
            cfg.MascotReactOnCopyFinished = MascotReactOnCopyFinished;
            cfg.MascotCopyFinishedAction = (MascotReactionAction)Math.Clamp(SelectedMascotCopyFinishedActionIndex, 0, 9);

            cfg.ShowMediaModuleOnBar = ShowMediaModuleOnBar;
            cfg.ShowMediaOnlyWhenPlaying = ShowMediaOnlyWhenPlaying;
            cfg.ShowMediaControlButtons = ShowMediaControlButtons;
            cfg.ShowMediaArtist = ShowMediaArtist;
            cfg.MediaMaxTitleWidth = Math.Clamp(MediaMaxTitleWidth, 90, 360);

            cfg.EnableGlobalHotkeys = EnableGlobalHotkeys;
            cfg.HotkeySearchEnabled = HotkeySearchEnabled;
            cfg.HotkeySearch = HotkeySearch.Trim();
            cfg.HotkeyAiEnabled = HotkeyAiEnabled;
            cfg.HotkeyAi = HotkeyAi.Trim();
            cfg.HotkeyAppDrawerEnabled = HotkeyAppDrawerEnabled;
            cfg.HotkeyAppDrawer = HotkeyAppDrawer.Trim();
            cfg.HotkeyControlCenterEnabled = HotkeyControlCenterEnabled;
            cfg.HotkeyControlCenter = HotkeyControlCenter.Trim();
            cfg.HotkeyToggleMinimizeEnabled = HotkeyToggleMinimizeEnabled;
            cfg.HotkeyToggleMinimize = HotkeyToggleMinimize.Trim();
            cfg.HotkeySettingsEnabled = HotkeySettingsEnabled;
            cfg.HotkeySettings = HotkeySettings.Trim();
            cfg.HotkeyMediaPlayPauseEnabled = HotkeyMediaPlayPauseEnabled;
            cfg.HotkeyMediaPlayPause = HotkeyMediaPlayPause.Trim();
            cfg.HotkeyToggleDarkModeEnabled = HotkeyToggleDarkModeEnabled;
            cfg.HotkeyToggleDarkMode = HotkeyToggleDarkMode.Trim();
            cfg.HotkeyToggleMicEnabled = HotkeyToggleMicEnabled;
            cfg.HotkeyToggleMic = HotkeyToggleMic.Trim();
            cfg.HotkeyScreenshotEnabled = HotkeyScreenshotEnabled;
            cfg.HotkeyScreenshot = HotkeyScreenshot.Trim();
            cfg.HotkeyClipboardEnabled = HotkeyClipboardEnabled;
            cfg.HotkeyClipboard = HotkeyClipboard.Trim();
            cfg.HotkeyTimerEnabled = HotkeyTimerEnabled;
            cfg.HotkeyTimer = HotkeyTimer.Trim();
            cfg.HotkeyScreenSelectEnabled = HotkeyScreenSelectEnabled;
            cfg.HotkeyScreenSelect = HotkeyScreenSelect.Trim();
            cfg.HotkeyReadScreenEnabled = HotkeyReadScreenEnabled;
            cfg.HotkeyReadScreen = HotkeyReadScreen.Trim();
            cfg.HotkeyVoiceCommandEnabled = HotkeyVoiceCommandEnabled;
            cfg.HotkeyVoiceCommand = HotkeyVoiceCommand.Trim();

            cfg.VoiceNameId = VoiceNameId.Trim();
            cfg.VoiceSpeakingRate = Math.Clamp(VoiceSpeakingRate, 0.5, 2.2);
            cfg.VoiceVolume = Math.Clamp(VoiceVolume, 0.1, 1.0);
            cfg.VoiceSpeakReplies = VoiceSpeakReplies;
            cfg.VoiceAutoSpeakAiGuess = VoiceAutoSpeakAiGuess;

            cfg.MarqueeOnlyMode = MarqueeOnlyMode;
            if (cfg.MarqueeOnlyMode) cfg.ShowMarquee = true;
            cfg.MarqueePlacement = (MarqueePlacement)Math.Clamp(SelectedMarqueePlacementIndex, 0, 4);
            cfg.MarqueeMessages = MarqueeLinesText
                .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
            cfg.MarqueeDirection = (MarqueeDirection)Math.Clamp(SelectedMarqueeDirectionIndex, 0, 1);
            cfg.MarqueeSpeedPxPerSec = Math.Clamp(MarqueeSpeed, 15, 220);
            cfg.MarqueeFontFamily = string.IsNullOrWhiteSpace(MarqueeFontFamily) ? "Segoe UI Variable Text" : MarqueeFontFamily.Trim();
            cfg.MarqueeFontSize = Math.Clamp(MarqueeFontSize, 10, 20);
            cfg.MarqueeTextColorHex = MarqueeTextColorHex.Trim();
            cfg.MarqueeBackgroundOpacity = Math.Clamp(MarqueeBackgroundOpacity, 0.0, 0.75);
            cfg.MarqueeSeparator = string.IsNullOrEmpty(MarqueeSeparator) ? "   ✦   " : MarqueeSeparator;
            cfg.MarqueePauseOnHover = MarqueePauseOnHover;
            cfg.MarqueeIncludeSystemStats = MarqueeIncludeSystemStats;
            cfg.MarqueePaused = MarqueePaused;

            cfg.AiProviderPresetId = preset.Id;
            cfg.AiProviderKind = preset.ProviderKind;
            cfg.AiBaseUrl = AiBaseUrl.Trim();
            cfg.AiModel = AiModel.Trim();
            cfg.AiSystemPrompt = AiSystemPrompt.Trim();
            cfg.AiTemperature = Math.Clamp(AiTemperature, 0.0, 2.0);
            cfg.AiMaxTokens = Math.Clamp(AiMaxTokens, 64, 8192);
            cfg.WebSearchUrlTemplate = string.IsNullOrWhiteSpace(WebSearchTemplate)
                ? "https://www.google.com/search?q={0}"
                : WebSearchTemplate.Trim();
        }, notify: false);

        _settings.SetApiKey(AiApiKeyInput);
        _systemControl.SetStartWithWindows(StartWithWindows);
        _themeService.Apply(_settings.Current);
        StatusBanner = $"Configurações salvas em {_settings.SettingsFilePath}";
    }

    private void LoadReorderableCollections(AppSettings cfg)
    {
        BarModules.Clear();
        var modDict = AppSettings.AllBarModulesCatalog.ToDictionary(x => x.Id, x => x.Label, StringComparer.OrdinalIgnoreCase);
        var seenMod = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddMod(string id)
        {
            if (!seenMod.Add(id) || !modDict.TryGetValue(id, out var label)) return;
            bool enabled = id switch
            {
                "leftactions" => cfg.ShowLeftQuickActions,
                "power" => cfg.ShowPowerButton,
                "drag" => cfg.ShowDragHandle,
                "brand" => cfg.ShowBrandButton,
                "drawer" => cfg.ShowAppDrawerButton,
                "dock" => cfg.ShowDock,
                "media" => cfg.ShowMediaModuleOnBar,
                "marquee" => cfg.ShowMarquee,
                "quickactions" => cfg.ShowQuickToggles,
                "search" => cfg.ShowSearchButton,
                "ai" => cfg.ShowAiButton,
                "stats" => cfg.ShowSystemStats,
                "clock" => cfg.ShowClock,
                "controls" => cfg.ShowBarControls,
                _ => true
            };
            BarModules.Add(new ReorderableBarModuleItem { Id = id, Label = label, IsEnabled = enabled });
        }

        if (cfg.BarModuleOrder != null)
            foreach (var id in cfg.BarModuleOrder) AddMod(id);
        foreach (var (id, _) in AppSettings.AllBarModulesCatalog) AddMod(id);

        QuickActions.Clear();
        var qaDict = AppSettings.AllQuickActionCatalog.ToDictionary(x => x.Id, x => (x.Label, x.Glyph), StringComparer.OrdinalIgnoreCase);
        var seenQa = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (cfg.QuickActionIds != null)
        {
            foreach (var id in cfg.QuickActionIds)
            {
                if (seenQa.Add(id) && qaDict.TryGetValue(id, out var info))
                    QuickActions.Add(new ReorderableQuickActionItem { Id = id, Label = info.Label, Glyph = info.Glyph, IsEnabled = true });
            }
        }
        foreach (var (id, label, glyph) in AppSettings.AllQuickActionCatalog)
        {
            if (seenQa.Add(id))
                QuickActions.Add(new ReorderableQuickActionItem { Id = id, Label = label, Glyph = glyph, IsEnabled = false });
        }

        ControlCenterTiles.Clear();
        var ccDict = AppSettings.AllControlCenterTilesCatalog.ToDictionary(x => x.Id, x => (x.Label, x.Glyph, x.Category), StringComparer.OrdinalIgnoreCase);
        var seenCc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var activeCc = cfg.ControlCenterTileIds is { Count: > 0 } ? cfg.ControlCenterTileIds : AppSettings.CreateDefaultControlCenterTileIds();

        foreach (var id in activeCc)
        {
            if (seenCc.Add(id) && ccDict.TryGetValue(id, out var info))
                ControlCenterTiles.Add(new ReorderableQuickActionItem { Id = id, Label = $"{info.Label}  ({info.Category})", Glyph = info.Glyph, IsEnabled = true });
        }
        foreach (var (id, label, glyph, category) in AppSettings.AllControlCenterTilesCatalog)
        {
            if (seenCc.Add(id))
                ControlCenterTiles.Add(new ReorderableQuickActionItem { Id = id, Label = $"{label}  ({category})", Glyph = glyph, IsEnabled = false });
        }

        ControlCenterCustomTiles.Clear();
        if (cfg.ControlCenterCustomTiles != null)
        {
            foreach (var ct in cfg.ControlCenterCustomTiles)
                ControlCenterCustomTiles.Add(ct);
        }
    }

    public void MoveControlCenterTile(ReorderableQuickActionItem item, int delta)
    {
        int idx = ControlCenterTiles.IndexOf(item);
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= ControlCenterTiles.Count) return;
        ControlCenterTiles.Move(idx, target);
    }

    public void EnableAllControlCenterTiles()
    {
        foreach (var t in ControlCenterTiles)
            t.IsEnabled = true;
        StatusBanner = "Todos os ícones da Central de Ações habilitados (clique em Aplicar & Salvar).";
    }

    public void AddCustomControlCenterTile()
    {
        if (string.IsNullOrWhiteSpace(NewCcTilePath)) return;
        string label = string.IsNullOrWhiteSpace(NewCcTileLabel)
            ? Path.GetFileNameWithoutExtension(NewCcTilePath)
            : NewCcTileLabel.Trim();

        var tile = new ControlCenterCustomTile
        {
            Label = string.IsNullOrWhiteSpace(label) ? "Atalho" : label,
            Subtitle = "Personalizado",
            TargetPath = NewCcTilePath.Trim(),
            IconGlyph = string.IsNullOrWhiteSpace(NewCcTileGlyph) ? "\uE71D" : NewCcTileGlyph.Trim(),
            AccentHex = string.IsNullOrWhiteSpace(NewCcTileAccent) ? "#C4B5FD" : NewCcTileAccent.Trim()
        };

        ControlCenterCustomTiles.Add(tile);
        NewCcTileLabel = string.Empty;
        NewCcTilePath = string.Empty;
        SaveAll();
        StatusBanner = $"Ícone \"{tile.Label}\" adicionado à Central de Ações!";
    }

    public void RemoveCustomControlCenterTile(ControlCenterCustomTile? tile)
    {
        if (tile == null) return;
        ControlCenterCustomTiles.Remove(tile);
        SaveAll();
        StatusBanner = $"Ícone \"{tile.Label}\" removido da Central de Ações.";
    }

    public void MoveBarModule(ReorderableBarModuleItem item, int delta)
    {
        int idx = BarModules.IndexOf(item);
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= BarModules.Count) return;
        BarModules.Move(idx, target);
    }

    public void MoveQuickAction(ReorderableQuickActionItem item, int delta)
    {
        int idx = QuickActions.IndexOf(item);
        int target = idx + delta;
        if (idx < 0 || target < 0 || target >= QuickActions.Count) return;
        QuickActions.Move(idx, target);
    }

    public void ApplyVelvetCleanImagePreset()
    {
        var d = new AppSettings();
        _settings.Update(cfg =>
        {
            cfg.VisualProfileVersion = AppSettings.CurrentVisualProfileVersion;
            cfg.ThemeId = d.ThemeId;
            cfg.Backdrop = d.Backdrop;
            cfg.BarThickness = d.BarThickness;
            cfg.BarLengthRatio = d.BarLengthRatio;
            cfg.EdgeMargin = d.EdgeMargin;
            cfg.CornerRadius = d.CornerRadius;
            cfg.SurfaceOpacity = d.SurfaceOpacity;
            cfg.ShowSpecularSheen = d.ShowSpecularSheen;
            cfg.BorderPrimaryHex = d.BorderPrimaryHex;
            cfg.BorderSecondaryHex = d.BorderSecondaryHex;
            cfg.BorderTertiaryHex = d.BorderTertiaryHex;
            cfg.BarBorderStyle = d.BarBorderStyle;
            cfg.BorderThickness = d.BorderThickness;
            cfg.BorderOpacity = d.BorderOpacity;
            cfg.NeonMode = d.NeonMode;
            cfg.NeonIntensity = d.NeonIntensity;

            cfg.IconContainerStyle = d.IconContainerStyle;
            cfg.IconVisualType = d.IconVisualType;
            cfg.IconColorTheme = d.IconColorTheme;
            cfg.CustomIconColorHex = d.CustomIconColorHex;
            cfg.IconSpacing = d.IconSpacing;
            cfg.BarSectionSpacing = d.BarSectionSpacing;
            cfg.IconBorderThickness = d.IconBorderThickness;
            cfg.IconBackgroundOpacity = d.IconBackgroundOpacity;

            cfg.CollapseAppsToDrawer = true;
            cfg.ShowLeftQuickActions = true;
            cfg.ShowPowerButton = true;
            cfg.CompactRightChevronOnly = true;
            cfg.ShowDragHandle = false;
            cfg.ShowBrandButton = false;
            cfg.ShowAppDrawerButton = false;
            cfg.ShowDock = true;
            cfg.ShowMarquee = false;
            cfg.MarqueeOnlyMode = false;
            cfg.ShowMediaModuleOnBar = true;
            cfg.ShowMediaOnlyWhenPlaying = true;
            cfg.ShowQuickToggles = true;
            cfg.ShowSearchButton = false;
            cfg.ShowAiButton = false;
            cfg.ShowSystemStats = true;
            cfg.ShowClock = true;
            cfg.ShowDateInClock = true;
            cfg.ShowSeconds = true;
            cfg.ShowBarControls = true;

            cfg.BarModuleOrder = AppSettings.CreateDefaultBarModuleOrder();
            cfg.LeftQuickActionIds = AppSettings.CreateDefaultLeftQuickActionIds();
            cfg.QuickActionIds = AppSettings.CreateDefaultQuickActionIds();
        });

        _themeService.Apply(_settings.Current);
        LoadFromCurrent();
        StatusBanner = "Aparência exata da imagem (Velvet Pill Clean) aplicada!";
    }

    public void ApplyClassicGlassPreset()
    {
        _settings.Update(cfg =>
        {
            cfg.VisualProfileVersion = AppSettings.CurrentVisualProfileVersion;
            cfg.ThemeId = "liquid-glass";
            cfg.BarThickness = 56;
            cfg.CornerRadius = 20;
            cfg.ShowSpecularSheen = true;
            cfg.NeonMode = NeonAnimationMode.ChromaFlow;
            cfg.NeonIntensity = 0.78;
            cfg.BorderPrimaryHex = "#00E5FF";
            cfg.BorderSecondaryHex = "#A855F7";
            cfg.BorderTertiaryHex = "#EC4899";
            cfg.BorderThickness = 2.0;
            cfg.IconContainerStyle = IconContainerStyle.GlassSquare;
            cfg.IconVisualType = IconVisualType.RealColor;
            cfg.IconColorTheme = IconColorTheme.ThemeAccent;
            cfg.IconSpacing = 6;
            cfg.BarSectionSpacing = 8;
            cfg.IconCornerRadius = 10;
            cfg.IconBorderThickness = 1.0;
            cfg.IconBackgroundOpacity = 0.16;
            cfg.CollapseAppsToDrawer = false;
            cfg.ShowLeftQuickActions = false;
            cfg.ShowPowerButton = false;
            cfg.CompactRightChevronOnly = false;
            cfg.ShowDragHandle = true;
            cfg.ShowBrandButton = true;
            cfg.ShowAppDrawerButton = true;
            cfg.ShowDock = true;
            cfg.ShowMarquee = true;
            cfg.MarqueeBackgroundOpacity = 0.14;
            cfg.ShowQuickToggles = true;
            cfg.ShowSearchButton = true;
            cfg.ShowAiButton = true;
            cfg.ShowSystemStats = true;
            cfg.ShowClock = true;
            cfg.ShowDateInClock = true;
            cfg.ShowBarControls = true;
            cfg.BarModuleOrder =
            [
                "drag", "brand", "drawer", "dock", "media", "marquee",
                "quickactions", "search", "ai", "stats", "clock", "controls", "leftactions", "power"
            ];
            cfg.QuickActionIds = ["mic", "darkmode", "wifi", "bluetooth", "screenshot", "controlcenter"];
        });

        _themeService.Apply(_settings.Current);
        LoadFromCurrent();
        StatusBanner = "Preset \"Estilo Clássico (Dock Glass)\" aplicado!";
    }

    [RelayCommand]
    public void ResetDefaults()
    {
        var defaults = new AppSettings();
        _settings.Update(cfg =>
        {
            cfg.Position = defaults.Position;
            cfg.ThemeId = defaults.ThemeId;
            cfg.Backdrop = defaults.Backdrop;
            cfg.CornerRadius = defaults.CornerRadius;
            cfg.SurfaceOpacity = defaults.SurfaceOpacity;
            cfg.BorderPrimaryHex = defaults.BorderPrimaryHex;
            cfg.BorderSecondaryHex = defaults.BorderSecondaryHex;
            cfg.BorderTertiaryHex = defaults.BorderTertiaryHex;
            cfg.BorderThickness = defaults.BorderThickness;
            cfg.BorderOpacity = defaults.BorderOpacity;
            cfg.NeonMode = defaults.NeonMode;
            cfg.NeonSpeed = defaults.NeonSpeed;
            cfg.NeonIntensity = defaults.NeonIntensity;
            cfg.AutoHide = defaults.AutoHide;
            cfg.ReserveAppBarSpace = defaults.ReserveAppBarSpace;
            cfg.VisualProfileVersion = AppSettings.CurrentVisualProfileVersion;
        });
        LoadFromCurrent();
        StatusBanner = "Valores padrão restaurados.";
    }
}


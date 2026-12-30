using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Services;
using AuraBar.WinUI.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace AuraBar.WinUI.Views;

public sealed partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private readonly IThemeService _theme;
    private readonly MascotSoundSynthesizer _mascotSound;
    private readonly MediaControlService _mediaService;
    private readonly NaturalVoiceService _naturalVoice;
    private readonly ISystemControlService _systemControl;
    private readonly UsbNotificationWindow _usbToast;
    private readonly List<VoiceDescriptor> _installedVoices = [];
    private readonly IntPtr _hwnd;
    private bool _syncing = true;
    private bool _isInitialized;

    public SettingsWindow(
        SettingsViewModel vm,
        ISettingsService settings,
        IWindowManagerService windowManager,
        IThemeService theme,
        MascotSoundSynthesizer mascotSound,
        MediaControlService mediaService,
        NaturalVoiceService naturalVoice,
        ISystemControlService systemControl,
        UsbNotificationWindow usbToast)
    {
        _vm = vm;
        _theme = theme;
        _mascotSound = mascotSound;
        _mediaService = mediaService;
        _naturalVoice = naturalVoice;
        _systemControl = systemControl;
        _usbToast = usbToast;
        _syncing = true;
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);
        var appWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(_hwnd));
        appWindow.Resize(new SizeInt32(980, 720));
        string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "rrzc-bar.ico");
        if (File.Exists(icoPath))
            appWindow.SetIcon(icoPath);

        var profile = ThemeProfile.GetById(settings.Current.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ApplyBackdrop(this, BackdropKind.Mica, profile.IsLightTheme);

        MonitorCombo.ItemsSource = _vm.Monitors;
        PinnedAppsList.ItemsSource = _vm.PinnedApps;
        AiPresetCombo.ItemsSource = _vm.AiPresets;
        BarModulesList.ItemsSource = _vm.BarModules;
        QuickActionsList.ItemsSource = _vm.QuickActions;
        ControlCenterTilesList.ItemsSource = _vm.ControlCenterTiles;
        ControlCenterCustomTilesList.ItemsSource = _vm.ControlCenterCustomTiles;

        _installedVoices.Clear();
        _installedVoices.AddRange(_naturalVoice.GetInstalledVoices());
        VoiceSelectCombo.ItemsSource = _installedVoices;

        _isInitialized = true;
        PopulateControlsFromViewModel();
    }

    private void PopulateControlsFromViewModel()
    {
        _syncing = true;
        try
        {
            AlwaysOnTopSwitch.IsOn = _vm.AlwaysOnTop;
            HideOnMaximizedSwitch.IsOn = _vm.HideWhenAppMaximized;
            RevealOnEdgeMaxSwitch.IsOn = _vm.RevealOnEdgeWhenMaximized;
            NotifyUsbSwitch.IsOn = _vm.NotifyUsbDevices;
            NotifyUsbSoundSwitch.IsOn = _vm.NotifyUsbPlaySound;
            UsbNotifySecondsSlider.Value = _vm.UsbNotificationSeconds;
            PosAlwaysOnTopSwitch.IsOn = _vm.AlwaysOnTop;
            PosHideOnMaxSwitch.IsOn = _vm.HideWhenAppMaximized;
            StartWithWindowsSwitch.IsOn = _vm.StartWithWindows;
            ShowDockCheck.IsChecked = _vm.ShowDock;
            ShowMarqueeCheck.IsChecked = _vm.ShowMarquee;
            ShowQuickTogglesCheck.IsChecked = _vm.ShowQuickToggles;
            ShowSearchCheck.IsChecked = _vm.ShowSearchButton;
            ShowAiCheck.IsChecked = _vm.ShowAiButton;
            ShowStatsCheck.IsChecked = _vm.ShowSystemStats;
            ShowClockCheck.IsChecked = _vm.ShowClock;
            ShowDateInClockSwitch.IsOn = _vm.ShowDateInClock;
            ShowSecondsCheck.IsChecked = _vm.ShowSeconds;

            IconContainerStyleCombo.SelectedIndex = Math.Clamp(_vm.SelectedIconContainerStyleIndex, 0, 4);
            IconVisualTypeCombo.SelectedIndex = Math.Clamp(_vm.SelectedIconVisualTypeIndex, 0, 2);
            IconColorThemeCombo.SelectedIndex = Math.Clamp(_vm.SelectedIconColorThemeIndex, 0, 7);
            CustomIconColorBox.Text = _vm.CustomIconColorHex;
            IconSpacingSlider.Value = _vm.IconSpacing;
            BarSectionSpacingSlider.Value = _vm.BarSectionSpacing;
            IconCornerRadiusSlider.Value = _vm.IconCornerRadius;
            IconBorderThicknessSlider.Value = _vm.IconBorderThickness;
            IconBgOpacitySlider.Value = _vm.IconBackgroundOpacity;

            PositionCombo.SelectedIndex = _vm.SelectedPositionIndex;
            MonitorCombo.SelectedIndex = Math.Clamp(_vm.SelectedMonitorIndex, 0, Math.Max(0, _vm.Monitors.Count - 1));
            LockPositionSwitch.IsOn = _vm.IsPositionLocked;
            AppBarSwitch.IsOn = _vm.ReserveAppBarSpace;
            AutoHideSwitch.IsOn = _vm.AutoHide;
            FloatingXBox.Value = _vm.FloatingX;
            FloatingYBox.Value = _vm.FloatingY;
            ThicknessSlider.Value = _vm.BarThickness;
            LengthSlider.Value = _vm.BarLengthPercent;
            MarginSlider.Value = _vm.EdgeMargin;

            BackdropCombo.SelectedIndex = _vm.SelectedBackdropIndex;
            CornerRadiusSlider.Value = _vm.CornerRadius;
            SurfaceOpacitySlider.Value = _vm.SurfaceOpacity;
            SpecularSheenSwitch.IsOn = _vm.ShowSpecularSheen;
            NeonModeCombo.SelectedIndex = Math.Clamp(_vm.SelectedNeonModeIndex, 0, 8);
            BarBorderStyleCombo.SelectedIndex = Math.Clamp(_vm.SelectedBarBorderStyleIndex, 0, 7);
            ColorPrimaryBox.Text = _vm.BorderPrimaryHex;
            ColorSecondaryBox.Text = _vm.BorderSecondaryHex;
            ColorTertiaryBox.Text = _vm.BorderTertiaryHex;
            BorderThicknessSlider.Value = _vm.BorderThickness;
            BorderOpacitySlider.Value = _vm.BorderOpacity;
            NeonSpeedSlider.Value = _vm.NeonSpeed;
            NeonIntensitySlider.Value = _vm.NeonIntensity;
            BorderGlowSpreadSlider.Value = _vm.BorderGlowSpread;
            BorderInnerRimSlider.Value = _vm.BorderInnerRimOpacity;
            BorderOuterShadowSwitch.IsOn = _vm.BorderShowOuterShadow;
            BorderShadowOpacitySlider.Value = _vm.BorderShadowOpacity;

            CcColumnsCombo.SelectedIndex = Math.Clamp(_vm.ControlCenterColumns - 2, 0, 2);
            CcTileStyleCombo.SelectedIndex = Math.Clamp(_vm.SelectedControlCenterTileStyleIndex, 0, 2);
            CcWidthSlider.Value = _vm.ControlCenterWidth;
            CcAudioSlidersSwitch.IsOn = _vm.ControlCenterShowAudioSliders;
            CcMediaCardSwitch.IsOn = _vm.ControlCenterShowMediaCard;
            CcFooterStatsSwitch.IsOn = _vm.ControlCenterShowSystemFooter;

            MenuOpenAnimCombo.SelectedIndex = Math.Clamp(_vm.SelectedMenuOpenAnimIndex, 0, 4);
            InlineTrayAnimCombo.SelectedIndex = Math.Clamp(_vm.SelectedInlineTrayAnimIndex, 0, 2);
            MenuHoverEffectCombo.SelectedIndex = Math.Clamp(_vm.SelectedMenuHoverEffectIndex, 0, 4);
            MenuClickEffectCombo.SelectedIndex = Math.Clamp(_vm.SelectedMenuClickEffectIndex, 0, 3);
            MenuAnimSpeedSlider.Value = _vm.MenuAnimationSpeed;
            MenuHoverScaleSlider.Value = _vm.MenuHoverScale;
            EnablePopupAnimsSwitch.IsOn = _vm.EnablePopupAnimations;
            EnableMouseSpotlightSwitch.IsOn = _vm.EnableMouseSpotlight;
            EnableAmbientAuroraSwitch.IsOn = _vm.EnableAmbientAurora;
            AmbientAuroraOpacitySlider.Value = _vm.AmbientAuroraOpacity;

            CollapseDrawerSwitch.IsOn = _vm.CollapseAppsToDrawer;
            AutoExpandBarSwitch.IsOn = _vm.AutoExpandBarForApps;
            MaxVisibleAppsSlider.Value = _vm.MaxVisibleDockApps;
            DockMagSwitch.IsOn = _vm.EnableDockMagnification;
            DockBounceSwitch.IsOn = _vm.EnableLaunchBounce;
            DockRunningSwitch.IsOn = _vm.ShowRunningIndicators;
            IconSizeSlider.Value = _vm.BaseIconSize;
            MaxScaleSlider.Value = _vm.MaxMagnificationScale;

            MascotEnabledSwitch.IsOn = _vm.MascotEnabled;
            MascotSoundSwitch.IsOn = _vm.MascotSoundEnabled;
            MascotSoundPackCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotSoundPackIndex, 0, 11);
            MascotDiameterSlider.Value = _vm.MascotDiameter;
            MascotFaceCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotFaceIndex, 0, 11);
            MascotIdleAnimCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotIdleAnimIndex, 0, 6);
            MascotFollowMouseSwitch.IsOn = _vm.MascotFollowMouse;
            MascotBlinkSwitch.IsOn = _vm.MascotBlinkEnabled;
            MascotNeonRingSwitch.IsOn = _vm.MascotNeonRingEnabled;
            MascotGlowIntensitySlider.Value = _vm.MascotGlowIntensity;
            MascotGlassSheenSlider.Value = _vm.MascotGlassSheenOpacity;
            MascotRingThicknessSlider.Value = _vm.MascotRingThickness;
            MascotRingOpacitySlider.Value = _vm.MascotRingOpacity;
            MascotInnerRimSlider.Value = _vm.MascotInnerRimOpacity;
            MascotShadowEnabledSwitch.IsOn = _vm.MascotShadowEnabled;
            MascotShadowOpacitySlider.Value = _vm.MascotShadowOpacity;
            MascotShadowSpreadSlider.Value = _vm.MascotShadowSpread;
            MascotBodyColorBox.Text = _vm.MascotBodyColorHex;
            MascotVisorColorBox.Text = _vm.MascotVisorColorHex;
            MascotEyeColorBox.Text = _vm.MascotEyeColorHex;
            MascotAccentColorBox.Text = _vm.MascotAccentColorHex;
            MascotCheekColorBox.Text = _vm.MascotCheekColorHex;
            MascotReactMusicSwitch.IsOn = _vm.MascotReactToMusic;
            MascotMusicHeadphonesSwitch.IsOn = _vm.MascotMusicHeadphones;
            MascotMusicMotionCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotMusicMotionIndex, 0, 5);
            MascotMusicEffectCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotMusicEffectIndex, 0, 5);
            MascotMusicSensitivitySlider.Value = _vm.MascotMusicSensitivity;
            MascotReactClickSwitch.IsOn = _vm.MascotReactOnMouseClick;
            MascotClickActionCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotMouseClickActionIndex, 0, 9);
            MascotReactFileSelectSwitch.IsOn = _vm.MascotReactOnFileSelected;
            MascotFileSelectActionCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotFileSelectedActionIndex, 0, 9);
            MascotReactCopyingSwitch.IsOn = _vm.MascotReactOnFileCopying;
            MascotCopyingActionCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotFileCopyingActionIndex, 0, 9);
            MascotReactCopyDoneSwitch.IsOn = _vm.MascotReactOnCopyFinished;
            MascotCopyDoneActionCombo.SelectedIndex = Math.Clamp(_vm.SelectedMascotCopyFinishedActionIndex, 0, 9);

            ShowMediaOnBarSwitch.IsOn = _vm.ShowMediaModuleOnBar;
            ShowMediaOnlyPlayingSwitch.IsOn = _vm.ShowMediaOnlyWhenPlaying;
            ShowMediaButtonsSwitch.IsOn = _vm.ShowMediaControlButtons;
            ShowMediaArtistSwitch.IsOn = _vm.ShowMediaArtist;
            MediaMaxTitleWidthSlider.Value = _vm.MediaMaxTitleWidth;

            EnableHotkeysSwitch.IsOn = _vm.EnableGlobalHotkeys;
            HkSearchCheck.IsChecked = _vm.HotkeySearchEnabled;
            HkSearchBox.Text = _vm.HotkeySearch;
            HkAiCheck.IsChecked = _vm.HotkeyAiEnabled;
            HkAiBox.Text = _vm.HotkeyAi;
            HkDrawerCheck.IsChecked = _vm.HotkeyAppDrawerEnabled;
            HkDrawerBox.Text = _vm.HotkeyAppDrawer;
            HkControlCheck.IsChecked = _vm.HotkeyControlCenterEnabled;
            HkControlBox.Text = _vm.HotkeyControlCenter;
            HkMinimizeCheck.IsChecked = _vm.HotkeyToggleMinimizeEnabled;
            HkMinimizeBox.Text = _vm.HotkeyToggleMinimize;
            HkSettingsCheck.IsChecked = _vm.HotkeySettingsEnabled;
            HkSettingsBox.Text = _vm.HotkeySettings;
            HkMediaCheck.IsChecked = _vm.HotkeyMediaPlayPauseEnabled;
            HkMediaBox.Text = _vm.HotkeyMediaPlayPause;
            HkDarkCheck.IsChecked = _vm.HotkeyToggleDarkModeEnabled;
            HkDarkBox.Text = _vm.HotkeyToggleDarkMode;
            HkMicCheck.IsChecked = _vm.HotkeyToggleMicEnabled;
            HkMicBox.Text = _vm.HotkeyToggleMic;
            HkShotCheck.IsChecked = _vm.HotkeyScreenshotEnabled;
            HkShotBox.Text = _vm.HotkeyScreenshot;
            HkClipCheck.IsChecked = _vm.HotkeyClipboardEnabled;
            HkClipBox.Text = _vm.HotkeyClipboard;
            HkTimerCheck.IsChecked = _vm.HotkeyTimerEnabled;
            HkTimerBox.Text = _vm.HotkeyTimer;
            HkScreenSelCheck.IsChecked = _vm.HotkeyScreenSelectEnabled;
            HkScreenSelBox.Text = _vm.HotkeyScreenSelect;
            HkReadScreenCheck.IsChecked = _vm.HotkeyReadScreenEnabled;
            HkReadScreenBox.Text = _vm.HotkeyReadScreen;
            HkVoiceCmdCheck.IsChecked = _vm.HotkeyVoiceCommandEnabled;
            HkVoiceCmdBox.Text = _vm.HotkeyVoiceCommand;

            int vIdx = _installedVoices.FindIndex(v => v.Id.Equals(_vm.VoiceNameId, StringComparison.OrdinalIgnoreCase));
            VoiceSelectCombo.SelectedIndex = vIdx >= 0 ? vIdx : (_installedVoices.Count > 0 ? 0 : -1);
            VoiceRateSlider.Value = _vm.VoiceSpeakingRate;
            VoiceVolumeSlider.Value = _vm.VoiceVolume;
            VoiceSpeakRepliesSwitch.IsOn = _vm.VoiceSpeakReplies;
            VoiceAutoSpeakGuessSwitch.IsOn = _vm.VoiceAutoSpeakAiGuess;

            MarqueeEnabledSwitch.IsOn = _vm.ShowMarquee;
            MarqueeOnlySwitch.IsOn = _vm.MarqueeOnlyMode;
            MarqueePausedSwitch.IsOn = _vm.MarqueePaused;
            MarqueePlacementCombo.SelectedIndex = Math.Clamp(_vm.SelectedMarqueePlacementIndex, 0, 4);
            MarqueeMessagesBox.Text = _vm.MarqueeLinesText;
            MarqueeDirectionCombo.SelectedIndex = _vm.SelectedMarqueeDirectionIndex;
            MarqueeFontBox.Text = _vm.MarqueeFontFamily;
            MarqueeFontSizeBox.Value = _vm.MarqueeFontSize;
            MarqueeTextColorBox.Text = _vm.MarqueeTextColorHex;
            MarqueeBgOpacitySlider.Value = _vm.MarqueeBackgroundOpacity;
            MarqueeSeparatorBox.Text = _vm.MarqueeSeparator;
            MarqueeSpeedSlider.Value = _vm.MarqueeSpeed;
            MarqueePauseHoverSwitch.IsOn = _vm.MarqueePauseOnHover;
            MarqueeStatsSwitch.IsOn = _vm.MarqueeIncludeSystemStats;

            AiPresetCombo.SelectedIndex = _vm.SelectedAiPresetIndex;
            AiBaseUrlBox.Text = _vm.AiBaseUrl;
            AiModelBox.Text = _vm.AiModel;
            AiApiKeyBox.Password = _vm.AiApiKeyInput;
            AiSystemPromptBox.Text = _vm.AiSystemPrompt;
            AiTempSlider.Value = _vm.AiTemperature;
            AiMaxTokensBox.Value = _vm.AiMaxTokens;
            WebSearchTemplateBox.Text = _vm.WebSearchTemplate;

            StatusBannerText.Text = _vm.StatusBanner;
            UpdateLiveNeonPreview();
            UpdateLiveMascotPreview();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void PullControlsToViewModel()
    {
        _vm.AlwaysOnTop = AlwaysOnTopSwitch.IsOn;
        _vm.HideWhenAppMaximized = HideOnMaximizedSwitch.IsOn;
        _vm.RevealOnEdgeWhenMaximized = RevealOnEdgeMaxSwitch.IsOn;
        _vm.NotifyUsbDevices = NotifyUsbSwitch.IsOn;
        _vm.NotifyUsbPlaySound = NotifyUsbSoundSwitch.IsOn;
        _vm.UsbNotificationSeconds = UsbNotifySecondsSlider.Value;
        _vm.StartWithWindows = StartWithWindowsSwitch.IsOn;
        _vm.ShowDock = ShowDockCheck.IsChecked ?? true;
        _vm.ShowMarquee = MarqueeEnabledSwitch.IsOn;
        ShowMarqueeCheck.IsChecked = MarqueeEnabledSwitch.IsOn;
        _vm.ShowQuickToggles = ShowQuickTogglesCheck.IsChecked ?? true;
        _vm.ShowSearchButton = ShowSearchCheck.IsChecked ?? true;
        _vm.ShowAiButton = ShowAiCheck.IsChecked ?? true;
        _vm.ShowSystemStats = ShowStatsCheck.IsChecked ?? true;
        _vm.ShowClock = ShowClockCheck.IsChecked ?? true;
        _vm.ShowDateInClock = ShowDateInClockSwitch.IsOn;
        _vm.ShowSeconds = ShowSecondsCheck.IsChecked ?? false;

        _vm.SelectedIconContainerStyleIndex = Math.Max(0, IconContainerStyleCombo.SelectedIndex);
        _vm.SelectedIconVisualTypeIndex = Math.Max(0, IconVisualTypeCombo.SelectedIndex);
        _vm.SelectedIconColorThemeIndex = Math.Max(0, IconColorThemeCombo.SelectedIndex);
        _vm.CustomIconColorHex = CustomIconColorBox.Text;
        _vm.IconSpacing = IconSpacingSlider.Value;
        _vm.BarSectionSpacing = BarSectionSpacingSlider.Value;
        _vm.IconCornerRadius = IconCornerRadiusSlider.Value;
        _vm.IconBorderThickness = IconBorderThicknessSlider.Value;
        _vm.IconBackgroundOpacity = IconBgOpacitySlider.Value;

        _vm.SelectedPositionIndex = Math.Max(0, PositionCombo.SelectedIndex);
        _vm.SelectedMonitorIndex = Math.Max(0, MonitorCombo.SelectedIndex);
        _vm.IsPositionLocked = LockPositionSwitch.IsOn;
        _vm.ReserveAppBarSpace = AppBarSwitch.IsOn;
        _vm.AutoHide = AutoHideSwitch.IsOn;
        _vm.FloatingX = double.IsNaN(FloatingXBox.Value) ? 100 : FloatingXBox.Value;
        _vm.FloatingY = double.IsNaN(FloatingYBox.Value) ? 24 : FloatingYBox.Value;
        _vm.BarThickness = ThicknessSlider.Value;
        _vm.BarLengthPercent = LengthSlider.Value;
        _vm.EdgeMargin = MarginSlider.Value;

        _vm.SelectedBackdropIndex = Math.Max(0, BackdropCombo.SelectedIndex);
        _vm.CornerRadius = CornerRadiusSlider.Value;
        _vm.SurfaceOpacity = SurfaceOpacitySlider.Value;
        _vm.ShowSpecularSheen = SpecularSheenSwitch.IsOn;
        _vm.SelectedNeonModeIndex = Math.Max(0, NeonModeCombo.SelectedIndex);
        _vm.SelectedBarBorderStyleIndex = Math.Max(0, BarBorderStyleCombo.SelectedIndex);
        _vm.BorderPrimaryHex = ColorPrimaryBox.Text;
        _vm.BorderSecondaryHex = ColorSecondaryBox.Text;
        _vm.BorderTertiaryHex = ColorTertiaryBox.Text;
        _vm.BorderThickness = BorderThicknessSlider.Value;
        _vm.BorderOpacity = BorderOpacitySlider.Value;
        _vm.NeonSpeed = NeonSpeedSlider.Value;
        _vm.NeonIntensity = NeonIntensitySlider.Value;
        _vm.BorderGlowSpread = BorderGlowSpreadSlider.Value;
        _vm.BorderInnerRimOpacity = BorderInnerRimSlider.Value;
        _vm.BorderShowOuterShadow = BorderOuterShadowSwitch.IsOn;
        _vm.BorderShadowOpacity = BorderShadowOpacitySlider.Value;

        _vm.ControlCenterColumns = Math.Clamp(CcColumnsCombo.SelectedIndex + 2, 2, 4);
        _vm.SelectedControlCenterTileStyleIndex = Math.Max(0, CcTileStyleCombo.SelectedIndex);
        _vm.ControlCenterWidth = CcWidthSlider.Value;
        _vm.ControlCenterShowAudioSliders = CcAudioSlidersSwitch.IsOn;
        _vm.ControlCenterShowMediaCard = CcMediaCardSwitch.IsOn;
        _vm.ControlCenterShowSystemFooter = CcFooterStatsSwitch.IsOn;

        _vm.SelectedMenuOpenAnimIndex = Math.Max(0, MenuOpenAnimCombo.SelectedIndex);
        _vm.SelectedInlineTrayAnimIndex = Math.Max(0, InlineTrayAnimCombo.SelectedIndex);
        _vm.SelectedMenuHoverEffectIndex = Math.Max(0, MenuHoverEffectCombo.SelectedIndex);
        _vm.SelectedMenuClickEffectIndex = Math.Max(0, MenuClickEffectCombo.SelectedIndex);
        _vm.MenuAnimationSpeed = MenuAnimSpeedSlider.Value;
        _vm.MenuHoverScale = MenuHoverScaleSlider.Value;
        _vm.EnablePopupAnimations = EnablePopupAnimsSwitch.IsOn;
        _vm.EnableMouseSpotlight = EnableMouseSpotlightSwitch.IsOn;
        _vm.EnableAmbientAurora = EnableAmbientAuroraSwitch.IsOn;
        _vm.AmbientAuroraOpacity = AmbientAuroraOpacitySlider.Value;

        _vm.CollapseAppsToDrawer = CollapseDrawerSwitch.IsOn;
        _vm.AutoExpandBarForApps = AutoExpandBarSwitch.IsOn;
        _vm.MaxVisibleDockApps = MaxVisibleAppsSlider.Value;
        _vm.EnableDockMagnification = DockMagSwitch.IsOn;
        _vm.EnableLaunchBounce = DockBounceSwitch.IsOn;
        _vm.ShowRunningIndicators = DockRunningSwitch.IsOn;
        _vm.BaseIconSize = IconSizeSlider.Value;
        _vm.MaxMagnificationScale = MaxScaleSlider.Value;

        _vm.MascotEnabled = MascotEnabledSwitch.IsOn;
        _vm.MascotSoundEnabled = MascotSoundSwitch.IsOn;
        _vm.SelectedMascotSoundPackIndex = Math.Max(0, MascotSoundPackCombo.SelectedIndex);
        _vm.MascotDiameter = MascotDiameterSlider.Value;
        _vm.SelectedMascotFaceIndex = Math.Max(0, MascotFaceCombo.SelectedIndex);
        _vm.SelectedMascotIdleAnimIndex = Math.Max(0, MascotIdleAnimCombo.SelectedIndex);
        _vm.MascotFollowMouse = MascotFollowMouseSwitch.IsOn;
        _vm.MascotBlinkEnabled = MascotBlinkSwitch.IsOn;
        _vm.MascotNeonRingEnabled = MascotNeonRingSwitch.IsOn;
        _vm.MascotGlowIntensity = MascotGlowIntensitySlider.Value;
        _vm.MascotGlassSheenOpacity = MascotGlassSheenSlider.Value;
        _vm.MascotRingThickness = MascotRingThicknessSlider.Value;
        _vm.MascotRingOpacity = MascotRingOpacitySlider.Value;
        _vm.MascotInnerRimOpacity = MascotInnerRimSlider.Value;
        _vm.MascotShadowEnabled = MascotShadowEnabledSwitch.IsOn;
        _vm.MascotShadowOpacity = MascotShadowOpacitySlider.Value;
        _vm.MascotShadowSpread = MascotShadowSpreadSlider.Value;
        _vm.MascotBodyColorHex = MascotBodyColorBox.Text;
        _vm.MascotVisorColorHex = MascotVisorColorBox.Text;
        _vm.MascotEyeColorHex = MascotEyeColorBox.Text;
        _vm.MascotAccentColorHex = MascotAccentColorBox.Text;
        _vm.MascotCheekColorHex = MascotCheekColorBox.Text;
        _vm.MascotReactToMusic = MascotReactMusicSwitch.IsOn;
        _vm.MascotMusicHeadphones = MascotMusicHeadphonesSwitch.IsOn;
        _vm.SelectedMascotMusicMotionIndex = Math.Max(0, MascotMusicMotionCombo.SelectedIndex);
        _vm.SelectedMascotMusicEffectIndex = Math.Max(0, MascotMusicEffectCombo.SelectedIndex);
        _vm.MascotMusicSensitivity = MascotMusicSensitivitySlider.Value;
        _vm.MascotReactOnMouseClick = MascotReactClickSwitch.IsOn;
        _vm.SelectedMascotMouseClickActionIndex = Math.Max(0, MascotClickActionCombo.SelectedIndex);
        _vm.MascotReactOnFileSelected = MascotReactFileSelectSwitch.IsOn;
        _vm.SelectedMascotFileSelectedActionIndex = Math.Max(0, MascotFileSelectActionCombo.SelectedIndex);
        _vm.MascotReactOnFileCopying = MascotReactCopyingSwitch.IsOn;
        _vm.SelectedMascotFileCopyingActionIndex = Math.Max(0, MascotCopyingActionCombo.SelectedIndex);
        _vm.MascotReactOnCopyFinished = MascotReactCopyDoneSwitch.IsOn;
        _vm.SelectedMascotCopyFinishedActionIndex = Math.Max(0, MascotCopyDoneActionCombo.SelectedIndex);

        _vm.ShowMediaModuleOnBar = ShowMediaOnBarSwitch.IsOn;
        _vm.ShowMediaOnlyWhenPlaying = ShowMediaOnlyPlayingSwitch.IsOn;
        _vm.ShowMediaControlButtons = ShowMediaButtonsSwitch.IsOn;
        _vm.ShowMediaArtist = ShowMediaArtistSwitch.IsOn;
        _vm.MediaMaxTitleWidth = MediaMaxTitleWidthSlider.Value;

        _vm.EnableGlobalHotkeys = EnableHotkeysSwitch.IsOn;
        _vm.HotkeySearchEnabled = HkSearchCheck.IsChecked ?? false;
        _vm.HotkeySearch = HkSearchBox.Text;
        _vm.HotkeyAiEnabled = HkAiCheck.IsChecked ?? false;
        _vm.HotkeyAi = HkAiBox.Text;
        _vm.HotkeyAppDrawerEnabled = HkDrawerCheck.IsChecked ?? false;
        _vm.HotkeyAppDrawer = HkDrawerBox.Text;
        _vm.HotkeyControlCenterEnabled = HkControlCheck.IsChecked ?? false;
        _vm.HotkeyControlCenter = HkControlBox.Text;
        _vm.HotkeyToggleMinimizeEnabled = HkMinimizeCheck.IsChecked ?? false;
        _vm.HotkeyToggleMinimize = HkMinimizeBox.Text;
        _vm.HotkeySettingsEnabled = HkSettingsCheck.IsChecked ?? false;
        _vm.HotkeySettings = HkSettingsBox.Text;
        _vm.HotkeyMediaPlayPauseEnabled = HkMediaCheck.IsChecked ?? false;
        _vm.HotkeyMediaPlayPause = HkMediaBox.Text;
        _vm.HotkeyToggleDarkModeEnabled = HkDarkCheck.IsChecked ?? false;
        _vm.HotkeyToggleDarkMode = HkDarkBox.Text;
        _vm.HotkeyToggleMicEnabled = HkMicCheck.IsChecked ?? false;
        _vm.HotkeyToggleMic = HkMicBox.Text;
        _vm.HotkeyScreenshotEnabled = HkShotCheck.IsChecked ?? false;
        _vm.HotkeyScreenshot = HkShotBox.Text;
        _vm.HotkeyClipboardEnabled = HkClipCheck.IsChecked ?? false;
        _vm.HotkeyClipboard = HkClipBox.Text;
        _vm.HotkeyTimerEnabled = HkTimerCheck.IsChecked ?? false;
        _vm.HotkeyTimer = HkTimerBox.Text;
        _vm.HotkeyScreenSelectEnabled = HkScreenSelCheck.IsChecked ?? false;
        _vm.HotkeyScreenSelect = HkScreenSelBox.Text;
        _vm.HotkeyReadScreenEnabled = HkReadScreenCheck.IsChecked ?? false;
        _vm.HotkeyReadScreen = HkReadScreenBox.Text;
        _vm.HotkeyVoiceCommandEnabled = HkVoiceCmdCheck.IsChecked ?? false;
        _vm.HotkeyVoiceCommand = HkVoiceCmdBox.Text;

        if (VoiceSelectCombo.SelectedIndex >= 0 && VoiceSelectCombo.SelectedIndex < _installedVoices.Count)
            _vm.VoiceNameId = _installedVoices[VoiceSelectCombo.SelectedIndex].Id;
        _vm.VoiceSpeakingRate = VoiceRateSlider.Value;
        _vm.VoiceVolume = VoiceVolumeSlider.Value;
        _vm.VoiceSpeakReplies = VoiceSpeakRepliesSwitch.IsOn;
        _vm.VoiceAutoSpeakAiGuess = VoiceAutoSpeakGuessSwitch.IsOn;

        _vm.MarqueeOnlyMode = MarqueeOnlySwitch.IsOn;
        _vm.MarqueePaused = MarqueePausedSwitch.IsOn;
        _vm.SelectedMarqueePlacementIndex = Math.Max(0, MarqueePlacementCombo.SelectedIndex);
        _vm.MarqueeLinesText = MarqueeMessagesBox.Text;
        _vm.SelectedMarqueeDirectionIndex = Math.Max(0, MarqueeDirectionCombo.SelectedIndex);
        _vm.MarqueeFontFamily = MarqueeFontBox.Text;
        _vm.MarqueeFontSize = double.IsNaN(MarqueeFontSizeBox.Value) ? 12.5 : MarqueeFontSizeBox.Value;
        _vm.MarqueeTextColorHex = MarqueeTextColorBox.Text;
        _vm.MarqueeBackgroundOpacity = MarqueeBgOpacitySlider.Value;
        _vm.MarqueeSeparator = MarqueeSeparatorBox.Text;
        _vm.MarqueeSpeed = MarqueeSpeedSlider.Value;
        _vm.MarqueePauseOnHover = MarqueePauseHoverSwitch.IsOn;
        _vm.MarqueeIncludeSystemStats = MarqueeStatsSwitch.IsOn;

        _vm.SelectedAiPresetIndex = Math.Max(0, AiPresetCombo.SelectedIndex);
        _vm.AiBaseUrl = AiBaseUrlBox.Text;
        _vm.AiModel = AiModelBox.Text;
        _vm.AiApiKeyInput = AiApiKeyBox.Password;
        _vm.AiSystemPrompt = AiSystemPromptBox.Text;
        _vm.AiTemperature = AiTempSlider.Value;
        _vm.AiMaxTokens = double.IsNaN(AiMaxTokensBox.Value) ? 1024 : (int)AiMaxTokensBox.Value;
        _vm.WebSearchTemplate = WebSearchTemplateBox.Text;
    }

    private void UpdateLiveNeonPreview()
    {
        if (!_isInitialized || _theme == null || LiveNeonPreview == null || LivePreviewSurface == null ||
            ColorPrimaryBox == null || ColorSecondaryBox == null || ColorTertiaryBox == null ||
            BorderThicknessSlider == null || BorderOpacitySlider == null || CornerRadiusSlider == null ||
            NeonModeCombo == null || NeonSpeedSlider == null || NeonIntensitySlider == null)
        {
            return;
        }
        LiveNeonPreview.PrimaryColor = _theme.ParseColor(ColorPrimaryBox.Text, Color.FromArgb(255, 0, 229, 255));
        LiveNeonPreview.SecondaryColor = _theme.ParseColor(ColorSecondaryBox.Text, Color.FromArgb(255, 168, 85, 247));
        LiveNeonPreview.TertiaryColor = _theme.ParseColor(ColorTertiaryBox.Text, Color.FromArgb(255, 236, 72, 153));
        LiveNeonPreview.BorderThicknessValue = BorderThicknessSlider.Value;
        LiveNeonPreview.BorderOpacity = BorderOpacitySlider.Value;
        LiveNeonPreview.CornerRadiusValue = CornerRadiusSlider.Value;
        LiveNeonPreview.AnimationMode = (NeonAnimationMode)Math.Clamp(NeonModeCombo.SelectedIndex, 0, 8);
        LiveNeonPreview.BorderStyle = (BarBorderStyle)Math.Clamp(BarBorderStyleCombo?.SelectedIndex ?? 0, 0, 7);
        LiveNeonPreview.AnimationSpeed = NeonSpeedSlider.Value;
        LiveNeonPreview.GlowIntensity = NeonIntensitySlider.Value;
        if (BorderGlowSpreadSlider != null) LiveNeonPreview.GlowSpread = BorderGlowSpreadSlider.Value;
        if (BorderInnerRimSlider != null) LiveNeonPreview.InnerRimOpacity = BorderInnerRimSlider.Value;
        if (BorderOuterShadowSwitch != null) LiveNeonPreview.ShowOuterShadow = BorderOuterShadowSwitch.IsOn;
        if (BorderShadowOpacitySlider != null) LiveNeonPreview.ShadowOpacity = BorderShadowOpacitySlider.Value;
        if (EnableMouseSpotlightSwitch != null) LiveNeonPreview.EnableMouseSpotlight = EnableMouseSpotlightSwitch.IsOn;
        if (EnableAmbientAuroraSwitch != null) LiveNeonPreview.EnableAmbientAurora = EnableAmbientAuroraSwitch.IsOn;
        if (AmbientAuroraOpacitySlider != null) LiveNeonPreview.AmbientAuroraOpacity = AmbientAuroraOpacitySlider.Value;
        LivePreviewSurface.CornerRadius = new CornerRadius(CornerRadiusSlider.Value);
    }

    public void SelectTab(string tag)
    {
        if (!_isInitialized || string.IsNullOrWhiteSpace(tag)) return;
        foreach (var obj in NavView.MenuItems)
        {
            if (obj is NavigationViewItem item && string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                NavView.SelectedItem = item;
                ShowTabByTag(tag);
                return;
            }
        }
    }

    private void ShowTabByTag(string tag)
    {
        TabGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        TabLayoutIcons.Visibility = tag == "LayoutIcons" ? Visibility.Visible : Visibility.Collapsed;
        TabPosition.Visibility = tag == "Position" ? Visibility.Visible : Visibility.Collapsed;
        TabThemesNeon.Visibility = tag == "ThemesNeon" ? Visibility.Visible : Visibility.Collapsed;
        TabControlCenter.Visibility = tag == "ControlCenter" ? Visibility.Visible : Visibility.Collapsed;
        TabAnimations.Visibility = tag == "Animations" ? Visibility.Visible : Visibility.Collapsed;
        TabDock.Visibility = tag == "Dock" ? Visibility.Visible : Visibility.Collapsed;
        TabMascot.Visibility = tag == "Mascot" ? Visibility.Visible : Visibility.Collapsed;
        TabMedia.Visibility = tag == "Media" ? Visibility.Visible : Visibility.Collapsed;
        TabHotkeys.Visibility = tag == "Hotkeys" ? Visibility.Visible : Visibility.Collapsed;
        TabMarquee.Visibility = tag == "Marquee" ? Visibility.Visible : Visibility.Collapsed;
        TabAiSearch.Visibility = tag == "AiSearch" ? Visibility.Visible : Visibility.Collapsed;
        TabVoiceOcr.Visibility = tag == "VoiceOcr" ? Visibility.Visible : Visibility.Collapsed;
        TabAbout.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;

        if (tag == "Mascot")
            UpdateLiveMascotPreview();
        else if (tag == "Media")
            _ = RefreshSettingsMediaPanelAsync();
    }

    private void VelvetCleanPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.ApplyVelvetCleanImagePreset();
        PopulateControlsFromViewModel();
    }

    private void ClassicGlassPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.ApplyClassicGlassPreset();
        PopulateControlsFromViewModel();
    }

    private void MoveModuleUpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ReorderableBarModuleItem item)
            _vm.MoveBarModule(item, -1);
    }

    private void MoveModuleDownBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ReorderableBarModuleItem item)
            _vm.MoveBarModule(item, +1);
    }

    private void MoveQuickActionUpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ReorderableQuickActionItem item)
            _vm.MoveQuickAction(item, -1);
    }

    private void MoveQuickActionDownBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ReorderableQuickActionItem item)
            _vm.MoveQuickAction(item, +1);
    }

    private void MoveCcTileUpBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ReorderableQuickActionItem item)
            _vm.MoveControlCenterTile(item, -1);
    }

    private void MoveCcTileDownBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ReorderableQuickActionItem item)
            _vm.MoveControlCenterTile(item, +1);
    }

    private void EnableAllCcTilesBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.EnableAllControlCenterTiles();
        StatusBannerText.Text = _vm.StatusBanner;
    }

    private async void BrowseCcTileBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".exe");
            picker.FileTypeFilter.Add(".lnk");
            picker.FileTypeFilter.Add(".bat");
            picker.FileTypeFilter.Add(".cmd");
            picker.FileTypeFilter.Add(".url");
            InitializeWithWindow.Initialize(picker, _hwnd);

            var file = await picker.PickSingleFileAsync();
            if (file != null)
            {
                NewCcTilePathBox.Text = file.Path;
                if (string.IsNullOrWhiteSpace(NewCcTileLabelBox.Text))
                    NewCcTileLabelBox.Text = Path.GetFileNameWithoutExtension(file.Path);
            }
        }
        catch { }
    }

    private void AddCcTileBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.NewCcTileLabel = NewCcTileLabelBox.Text;
        _vm.NewCcTilePath = NewCcTilePathBox.Text;
        _vm.NewCcTileGlyph = NewCcTileGlyphBox.Text;
        _vm.NewCcTileAccent = NewCcTileAccentBox.Text;
        _vm.AddCustomControlCenterTile();
        NewCcTileLabelBox.Text = string.Empty;
        NewCcTilePathBox.Text = string.Empty;
        StatusBannerText.Text = _vm.StatusBanner;
    }

    private void RemoveCcTileBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ControlCenterCustomTile tile)
        {
            _vm.RemoveCustomControlCenterTile(tile);
            StatusBannerText.Text = _vm.StatusBanner;
        }
    }

    private void BorderQuickPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string preset) return;
        _syncing = true;
        try
        {
            switch (preset)
            {
                case "pill-glass":
                    BarBorderStyleCombo.SelectedIndex = (int)BarBorderStyle.PillGlassRim;
                    NeonModeCombo.SelectedIndex = (int)NeonAnimationMode.StaticGlow;
                    BorderThicknessSlider.Value = 1.5;
                    BorderOpacitySlider.Value = 0.88;
                    NeonIntensitySlider.Value = 0.45;
                    BorderGlowSpreadSlider.Value = 1.25;
                    BorderInnerRimSlider.Value = 0.48;
                    BorderOuterShadowSwitch.IsOn = true;
                    break;
                case "bottom-glow":
                    BarBorderStyleCombo.SelectedIndex = (int)BarBorderStyle.BottomAccent;
                    NeonModeCombo.SelectedIndex = (int)NeonAnimationMode.Breathing;
                    BorderThicknessSlider.Value = 2.0;
                    BorderOpacitySlider.Value = 0.92;
                    NeonIntensitySlider.Value = 0.85;
                    BorderGlowSpreadSlider.Value = 1.6;
                    BorderInnerRimSlider.Value = 0.35;
                    BorderOuterShadowSwitch.IsOn = true;
                    break;
                case "comet":
                    BarBorderStyleCombo.SelectedIndex = (int)BarBorderStyle.PillGlassRim;
                    NeonModeCombo.SelectedIndex = (int)NeonAnimationMode.CometOrbit;
                    BorderThicknessSlider.Value = 1.75;
                    BorderOpacitySlider.Value = 0.90;
                    NeonIntensitySlider.Value = 0.75;
                    BorderGlowSpreadSlider.Value = 1.4;
                    NeonSpeedSlider.Value = 1.1;
                    break;
                case "dual-wave":
                    BarBorderStyleCombo.SelectedIndex = (int)BarBorderStyle.TopBottomRim;
                    NeonModeCombo.SelectedIndex = (int)NeonAnimationMode.DualWave;
                    BorderThicknessSlider.Value = 1.75;
                    BorderOpacitySlider.Value = 0.92;
                    NeonIntensitySlider.Value = 0.85;
                    BorderGlowSpreadSlider.Value = 1.5;
                    break;
                case "spotlight":
                    BarBorderStyleCombo.SelectedIndex = (int)BarBorderStyle.PillGlassRim;
                    NeonModeCombo.SelectedIndex = (int)NeonAnimationMode.MouseSpotlight;
                    BorderThicknessSlider.Value = 1.5;
                    BorderOpacitySlider.Value = 0.86;
                    NeonIntensitySlider.Value = 0.75;
                    BorderGlowSpreadSlider.Value = 1.4;
                    EnableMouseSpotlightSwitch.IsOn = true;
                    break;
            }
        }
        finally
        {
            _syncing = false;
        }
        UpdateLiveNeonPreview();
        StatusBannerText.Text = "Preset de borda aplicado no preview (clique em Aplicar & Salvar para confirmar).";
    }

    private void AnimPresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string preset) return;
        switch (preset)
        {
            case "vivid":
                MenuOpenAnimCombo.SelectedIndex = (int)MenuOpenAnimation.LiquidExpand;
                InlineTrayAnimCombo.SelectedIndex = (int)InlineTrayAnimation.StaggerCascade;
                MenuHoverEffectCombo.SelectedIndex = (int)MenuHoverEffect.MagneticGlow;
                MenuClickEffectCombo.SelectedIndex = (int)MenuClickEffect.Bounce;
                MenuAnimSpeedSlider.Value = 1.2;
                MenuHoverScaleSlider.Value = 1.20;
                EnablePopupAnimsSwitch.IsOn = true;
                EnableMouseSpotlightSwitch.IsOn = true;
                EnableAmbientAuroraSwitch.IsOn = true;
                AmbientAuroraOpacitySlider.Value = 0.24;
                break;
            case "minimal":
                MenuOpenAnimCombo.SelectedIndex = (int)MenuOpenAnimation.None;
                InlineTrayAnimCombo.SelectedIndex = (int)InlineTrayAnimation.Instant;
                MenuHoverEffectCombo.SelectedIndex = (int)MenuHoverEffect.None;
                MenuClickEffectCombo.SelectedIndex = (int)MenuClickEffect.None;
                MenuAnimSpeedSlider.Value = 1.0;
                MenuHoverScaleSlider.Value = 1.0;
                EnablePopupAnimsSwitch.IsOn = false;
                EnableMouseSpotlightSwitch.IsOn = false;
                EnableAmbientAuroraSwitch.IsOn = false;
                AmbientAuroraOpacitySlider.Value = 0.0;
                break;
            default:
                MenuOpenAnimCombo.SelectedIndex = (int)MenuOpenAnimation.SpringPop;
                InlineTrayAnimCombo.SelectedIndex = (int)InlineTrayAnimation.StaggerCascade;
                MenuHoverEffectCombo.SelectedIndex = (int)MenuHoverEffect.SoftScale;
                MenuClickEffectCombo.SelectedIndex = (int)MenuClickEffect.Bounce;
                MenuAnimSpeedSlider.Value = 1.0;
                MenuHoverScaleSlider.Value = 1.14;
                EnablePopupAnimsSwitch.IsOn = true;
                EnableMouseSpotlightSwitch.IsOn = true;
                EnableAmbientAuroraSwitch.IsOn = false;
                AmbientAuroraOpacitySlider.Value = 0.16;
                break;
        }
        StatusBannerText.Text = "Perfil de animações carregado (clique em Aplicar & Salvar para aplicar).";
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (!_isInitialized || TabGeneral == null) return;
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
            ShowTabByTag(tag);
    }

    private void UpdateLiveMascotPreview()
    {
        if (!_isInitialized || _theme == null || LiveMascotPreview == null ||
            MascotFaceCombo == null || MascotIdleAnimCombo == null ||
            MascotBodyColorBox == null || MascotVisorColorBox == null ||
            MascotEyeColorBox == null || MascotAccentColorBox == null || MascotCheekColorBox == null)
        {
            return;
        }

        LiveMascotPreview.FaceStyle = (MascotFaceStyle)Math.Clamp(MascotFaceCombo.SelectedIndex, 0, 11);
        LiveMascotPreview.IdleAnimation = (MascotAnimationStyle)Math.Clamp(MascotIdleAnimCombo.SelectedIndex, 0, 6);
        LiveMascotPreview.FollowMouse = MascotFollowMouseSwitch.IsOn;
        LiveMascotPreview.BlinkEnabled = MascotBlinkSwitch.IsOn;
        LiveMascotPreview.NeonRingEnabled = MascotNeonRingSwitch.IsOn;
        if (MascotGlowIntensitySlider != null) LiveMascotPreview.GlowIntensity = MascotGlowIntensitySlider.Value;
        if (MascotGlassSheenSlider != null) LiveMascotPreview.GlassSheenOpacity = MascotGlassSheenSlider.Value;
        if (MascotRingThicknessSlider != null) LiveMascotPreview.RingThickness = MascotRingThicknessSlider.Value;
        if (MascotRingOpacitySlider != null) LiveMascotPreview.RingOpacity = MascotRingOpacitySlider.Value;
        if (MascotInnerRimSlider != null) LiveMascotPreview.InnerRimOpacity = MascotInnerRimSlider.Value;
        if (MascotShadowEnabledSwitch != null) LiveMascotPreview.ShadowEnabled = MascotShadowEnabledSwitch.IsOn;
        if (MascotShadowOpacitySlider != null) LiveMascotPreview.ShadowOpacity = MascotShadowOpacitySlider.Value;
        if (MascotShadowSpreadSlider != null) LiveMascotPreview.ShadowSpread = MascotShadowSpreadSlider.Value;
        LiveMascotPreview.ReactToMusic = MascotReactMusicSwitch.IsOn;
        LiveMascotPreview.MusicHeadphonesEnabled = MascotMusicHeadphonesSwitch.IsOn;
        LiveMascotPreview.MusicMotionStyle = (MascotMusicMotionStyle)Math.Clamp(MascotMusicMotionCombo.SelectedIndex, 0, 5);
        LiveMascotPreview.MusicEffectStyle = (MascotMusicEffectStyle)Math.Clamp(MascotMusicEffectCombo.SelectedIndex, 0, 5);
        LiveMascotPreview.MusicSensitivity = MascotMusicSensitivitySlider.Value;

        LiveMascotPreview.BodyColor = _theme.ParseColor(MascotBodyColorBox.Text, Color.FromArgb(255, 226, 232, 240));
        LiveMascotPreview.VisorColor = _theme.ParseColor(MascotVisorColorBox.Text, Color.FromArgb(255, 15, 23, 42));
        LiveMascotPreview.EyeColor = _theme.ParseColor(MascotEyeColorBox.Text, Color.FromArgb(255, 0, 229, 255));
        LiveMascotPreview.AccentColor = _theme.ParseColor(MascotAccentColorBox.Text, Color.FromArgb(255, 168, 85, 247));
        LiveMascotPreview.CheekColor = _theme.ParseColor(MascotCheekColorBox.Text, Color.FromArgb(255, 236, 72, 153));
    }

    private void MascotPreviewInput_Changed(object sender, object e)
    {
        if (!_isInitialized || _syncing) return;
        UpdateLiveMascotPreview();
    }

    private void ShowMarqueeCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _syncing || MarqueeEnabledSwitch == null) return;
        _syncing = true;
        MarqueeEnabledSwitch.IsOn = ShowMarqueeCheck.IsChecked ?? true;
        _syncing = false;
    }

    private void MarqueeEnabledSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _syncing || ShowMarqueeCheck == null) return;
        _syncing = true;
        ShowMarqueeCheck.IsChecked = MarqueeEnabledSwitch.IsOn;
        _syncing = false;
    }

    private void PosOverlaySync_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _syncing) return;
        _syncing = true;
        try
        {
            if (ReferenceEquals(sender, PosAlwaysOnTopSwitch))
                AlwaysOnTopSwitch.IsOn = PosAlwaysOnTopSwitch.IsOn;
            else if (ReferenceEquals(sender, PosHideOnMaxSwitch))
                HideOnMaximizedSwitch.IsOn = PosHideOnMaxSwitch.IsOn;
            else if (ReferenceEquals(sender, AlwaysOnTopSwitch))
                PosAlwaysOnTopSwitch.IsOn = AlwaysOnTopSwitch.IsOn;
            else if (ReferenceEquals(sender, HideOnMaximizedSwitch))
                PosHideOnMaxSwitch.IsOn = HideOnMaximizedSwitch.IsOn;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void RootGrid_PointerMoved(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (!_isInitialized) return;

        if (TabThemesNeon.Visibility == Visibility.Visible && LiveNeonPreview != null)
        {
            var ptNeon = e.GetCurrentPoint(LiveNeonPreview).Position;
            bool inside = ptNeon.X >= -20 && ptNeon.Y >= -20 && ptNeon.X <= LiveNeonPreview.ActualWidth + 20 && ptNeon.Y <= LiveNeonPreview.ActualHeight + 20;
            LiveNeonPreview.IsHovered = inside;
            LiveNeonPreview.SetPointerPosition(ptNeon.X, ptNeon.Y, inside);
        }

        if (TabMascot.Visibility != Visibility.Visible || LiveMascotPreview == null) return;
        var pt = e.GetCurrentPoint(LiveMascotPreview).Position;
        double cx = LiveMascotPreview.ActualWidth * 0.5;
        double cy = LiveMascotPreview.ActualHeight * 0.5;
        LiveMascotPreview.TargetLookX = (float)Math.Tanh((pt.X - cx) / 140.0);
        LiveMascotPreview.TargetLookY = (float)Math.Tanh((pt.Y - cy) / 140.0);
    }

    private void MascotPaletteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string preset) return;
        _syncing = true;
        try
        {
            switch (preset)
            {
                case "velvet":
                    MascotBodyColorBox.Text = "#DDD6FE";
                    MascotVisorColorBox.Text = "#1B1130";
                    MascotEyeColorBox.Text = "#C4B5FD";
                    MascotAccentColorBox.Text = "#9D7BFF";
                    MascotCheekColorBox.Text = "#F472B6";
                    break;
                case "kawaii":
                    MascotBodyColorBox.Text = "#FCE7F3";
                    MascotVisorColorBox.Text = "#2B142C";
                    MascotEyeColorBox.Text = "#F472B6";
                    MascotAccentColorBox.Text = "#C084FC";
                    MascotCheekColorBox.Text = "#FB7185";
                    break;
                case "matrix":
                    MascotBodyColorBox.Text = "#D1FAE5";
                    MascotVisorColorBox.Text = "#071C14";
                    MascotEyeColorBox.Text = "#34D399";
                    MascotAccentColorBox.Text = "#10B981";
                    MascotCheekColorBox.Text = "#22D3EE";
                    break;
                case "solar":
                    MascotBodyColorBox.Text = "#FEF3C7";
                    MascotVisorColorBox.Text = "#1F160A";
                    MascotEyeColorBox.Text = "#FBBF24";
                    MascotAccentColorBox.Text = "#F97316";
                    MascotCheekColorBox.Text = "#FB7185";
                    break;
                default:
                    MascotBodyColorBox.Text = "#E2E8F0";
                    MascotVisorColorBox.Text = "#0F172A";
                    MascotEyeColorBox.Text = "#00E5FF";
                    MascotAccentColorBox.Text = "#A855F7";
                    MascotCheekColorBox.Text = "#EC4899";
                    break;
            }
        }
        finally
        {
            _syncing = false;
        }
        UpdateLiveMascotPreview();
    }

    private void TestMascotEventBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string evt) return;
        UpdateLiveMascotPreview();

        (MascotReactionAction action, MascotSoundKind sound) = evt switch
        {
            "FileSelected" => ((MascotReactionAction)Math.Clamp(MascotFileSelectActionCombo.SelectedIndex, 0, 9), MascotSoundKind.FileSelect),
            "FileCopying" => ((MascotReactionAction)Math.Clamp(MascotCopyingActionCombo.SelectedIndex, 0, 9), MascotSoundKind.Working),
            "CopyFinished" => ((MascotReactionAction)Math.Clamp(MascotCopyDoneActionCombo.SelectedIndex, 0, 9), MascotSoundKind.Celebrate),
            _ => ((MascotReactionAction)Math.Clamp(MascotClickActionCombo.SelectedIndex, 0, 9), MascotSoundKind.Chirp)
        };

        if (action == MascotReactionAction.None) return;
        if (action != MascotReactionAction.SoundOnly)
            LiveMascotPreview.TriggerReaction(action, 1.5f);

        var pack = (MascotSoundPack)Math.Clamp(MascotSoundPackCombo.SelectedIndex, 0, 11);
        _mascotSound.Play(sound, MascotSoundSwitch.IsOn, pack);
    }

    private void MascotSoundPackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || _syncing || MascotSoundPackCombo == null) return;
        var pack = (MascotSoundPack)Math.Clamp(MascotSoundPackCombo.SelectedIndex, 0, 11);
        LiveMascotPreview?.TriggerReaction(MascotReactionAction.WinkChirp, 0.9f);
        _mascotSound.Play(MascotSoundKind.Greet, true, pack);
    }

    private void TestMascotSoundPackBtn_Click(object sender, RoutedEventArgs e)
    {
        var pack = (MascotSoundPack)Math.Clamp(MascotSoundPackCombo.SelectedIndex, 0, 11);
        LiveMascotPreview.TriggerReaction(MascotReactionAction.HappyJump, 1.1f);
        _mascotSound.Play(MascotSoundKind.Celebrate, true, pack);
    }

    private void TestMascotMusicBtn_Click(object sender, RoutedEventArgs e)
    {
        UpdateLiveMascotPreview();
        LiveMascotPreview.ReactToMusic = true;
        LiveMascotPreview.TriggerMusicPreview(4.5f);
        var pack = (MascotSoundPack)Math.Clamp(MascotSoundPackCombo.SelectedIndex, 0, 11);
        _mascotSound.Play(MascotSoundKind.Celebrate, MascotSoundSwitch.IsOn, pack);
    }

    private async Task RefreshSettingsMediaPanelAsync()
    {
        var snap = await _mediaService.RefreshAsync();
        if (!snap.HasSession)
        {
            MediaNowStatusText.Text = "Nenhuma mídia reproduzindo no momento";
            MediaNowTitleText.Text = "—";
            MediaNowArtistText.Text = "Toque qualquer música ou vídeo (Spotify, YouTube, VLC, etc.) para controlar aqui ou na barra.";
            SettingsMediaPlayPauseBtn.Content = "▶ Reproduzir";
            return;
        }

        MediaNowStatusText.Text = snap.IsPlaying
            ? $"▶ Tocando agora • Fonte: {snap.SourceApp}"
            : $"⏸ Pausado • Fonte: {snap.SourceApp}";
        MediaNowTitleText.Text = snap.Title;
        MediaNowArtistText.Text = string.IsNullOrWhiteSpace(snap.Artist) ? snap.SourceApp : snap.Artist;
        SettingsMediaPlayPauseBtn.Content = snap.IsPlaying ? "⏸ Pausar" : "▶ Retomar";
    }

    private async void RefreshMediaStatusBtn_Click(object sender, RoutedEventArgs e) => await RefreshSettingsMediaPanelAsync();

    private async void SettingsMediaPrevBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.PreviousTrackAsync();
        await Task.Delay(200);
        await RefreshSettingsMediaPanelAsync();
    }

    private async void SettingsMediaPlayPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.TogglePlayPauseAsync();
        await Task.Delay(200);
        await RefreshSettingsMediaPanelAsync();
    }

    private async void SettingsMediaNextBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.NextTrackAsync();
        await Task.Delay(200);
        await RefreshSettingsMediaPanelAsync();
    }

    private void HotkeyBox_PreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (sender is not TextBox box) return;

        if (e.Key is Windows.System.VirtualKey.Back or Windows.System.VirtualKey.Delete)
        {
            box.Text = string.Empty;
            e.Handled = true;
            return;
        }

        bool ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        bool alt = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        bool shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        bool win = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.LeftWindows)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down) ||
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.RightWindows)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        string formatted = GlobalHotkeyService.FormatKeyCombo(ctrl, alt, shift, win, e.Key);
        if (!string.IsNullOrEmpty(formatted))
        {
            box.Text = formatted;
            StatusBannerText.Text = $"Atalho capturado: {formatted} (clique em Aplicar & Salvar para ativar)";
        }
        e.Handled = true;
    }

    private void ClearHotkeyBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        switch (tag)
        {
            case "Search": HkSearchBox.Text = string.Empty; HkSearchCheck.IsChecked = false; break;
            case "Ai": HkAiBox.Text = string.Empty; HkAiCheck.IsChecked = false; break;
            case "Drawer": HkDrawerBox.Text = string.Empty; HkDrawerCheck.IsChecked = false; break;
            case "Control": HkControlBox.Text = string.Empty; HkControlCheck.IsChecked = false; break;
            case "Minimize": HkMinimizeBox.Text = string.Empty; HkMinimizeCheck.IsChecked = false; break;
            case "Settings": HkSettingsBox.Text = string.Empty; HkSettingsCheck.IsChecked = false; break;
            case "Media": HkMediaBox.Text = string.Empty; HkMediaCheck.IsChecked = false; break;
            case "Dark": HkDarkBox.Text = string.Empty; HkDarkCheck.IsChecked = false; break;
            case "Mic": HkMicBox.Text = string.Empty; HkMicCheck.IsChecked = false; break;
            case "Shot": HkShotBox.Text = string.Empty; HkShotCheck.IsChecked = false; break;
            case "Clip": HkClipBox.Text = string.Empty; HkClipCheck.IsChecked = false; break;
            case "Timer": HkTimerBox.Text = string.Empty; HkTimerCheck.IsChecked = false; break;
            case "ScreenSel": HkScreenSelBox.Text = string.Empty; HkScreenSelCheck.IsChecked = false; break;
            case "ReadScreen": HkReadScreenBox.Text = string.Empty; HkReadScreenCheck.IsChecked = false; break;
            case "VoiceCmd": HkVoiceCmdBox.Text = string.Empty; HkVoiceCmdCheck.IsChecked = false; break;
        }
    }

    private void ResetHotkeysBtn_Click(object sender, RoutedEventArgs e)
    {
        var d = new AppSettings();
        EnableHotkeysSwitch.IsOn = true;
        HkSearchCheck.IsChecked = d.HotkeySearchEnabled; HkSearchBox.Text = d.HotkeySearch;
        HkAiCheck.IsChecked = d.HotkeyAiEnabled; HkAiBox.Text = d.HotkeyAi;
        HkDrawerCheck.IsChecked = d.HotkeyAppDrawerEnabled; HkDrawerBox.Text = d.HotkeyAppDrawer;
        HkControlCheck.IsChecked = d.HotkeyControlCenterEnabled; HkControlBox.Text = d.HotkeyControlCenter;
        HkMinimizeCheck.IsChecked = d.HotkeyToggleMinimizeEnabled; HkMinimizeBox.Text = d.HotkeyToggleMinimize;
        HkSettingsCheck.IsChecked = d.HotkeySettingsEnabled; HkSettingsBox.Text = d.HotkeySettings;
        HkMediaCheck.IsChecked = d.HotkeyMediaPlayPauseEnabled; HkMediaBox.Text = d.HotkeyMediaPlayPause;
        HkDarkCheck.IsChecked = d.HotkeyToggleDarkModeEnabled; HkDarkBox.Text = d.HotkeyToggleDarkMode;
        HkMicCheck.IsChecked = d.HotkeyToggleMicEnabled; HkMicBox.Text = d.HotkeyToggleMic;
        HkShotCheck.IsChecked = d.HotkeyScreenshotEnabled; HkShotBox.Text = d.HotkeyScreenshot;
        HkClipCheck.IsChecked = d.HotkeyClipboardEnabled; HkClipBox.Text = d.HotkeyClipboard;
        HkTimerCheck.IsChecked = d.HotkeyTimerEnabled; HkTimerBox.Text = d.HotkeyTimer;
        HkScreenSelCheck.IsChecked = d.HotkeyScreenSelectEnabled; HkScreenSelBox.Text = d.HotkeyScreenSelect;
        HkReadScreenCheck.IsChecked = d.HotkeyReadScreenEnabled; HkReadScreenBox.Text = d.HotkeyReadScreen;
        HkVoiceCmdCheck.IsChecked = d.HotkeyVoiceCommandEnabled; HkVoiceCmdBox.Text = d.HotkeyVoiceCommand;
        StatusBannerText.Text = "Atalhos padrão restaurados (clique em Aplicar & Salvar).";
    }

    private async void TestNaturalVoiceBtn_Click(object sender, RoutedEventArgs e)
    {
        PullControlsToViewModel();
        _vm.SaveAll();
        await _naturalVoice.SpeakAsync("Olá! Eu sou a voz natural da RRZC BAR, criada por Rafael Rodrigo. Estou pronta para ler o seu ecrã e executar comandos de voz.");
    }

    private void StopNaturalVoiceBtn_Click(object sender, RoutedEventArgs e) => _naturalVoice.Stop();

    private void OpenWindowsSpeechSettingsBtn_Click(object sender, RoutedEventArgs e)
        => _systemControl.OpenWindowsSettings("privacy-speech");

    private void AboutOpenUrlBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string url && !string.IsNullOrWhiteSpace(url))
            _systemControl.LaunchTarget(url);
    }

    private void AboutCopyTextBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string text && !string.IsNullOrWhiteSpace(text))
        {
            var dp = new Windows.ApplicationModel.DataTransfer.DataPackage();
            dp.SetText(text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dp);
            StatusBannerText.Text = $"Copiado para a área de transferência: {text}";
        }
    }

    private void NeonPreviewInput_Changed(object sender, object e)
    {
        if (!_isInitialized || _syncing) return;
        UpdateLiveNeonPreview();
    }

    private void ThemePresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            _vm.ApplyThemePreset(id);
            PopulateControlsFromViewModel();
        }
    }

    private void AiPresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || _syncing || AiPresetCombo.SelectedIndex < 0) return;
        _vm.SelectedAiPresetIndex = AiPresetCombo.SelectedIndex;
        AiBaseUrlBox.Text = _vm.AiBaseUrl;
        AiModelBox.Text = _vm.AiModel;
    }

    private async void BrowseAppBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".exe");
            picker.FileTypeFilter.Add(".lnk");
            picker.FileTypeFilter.Add(".bat");
            picker.FileTypeFilter.Add(".cmd");
            picker.FileTypeFilter.Add(".url");
            InitializeWithWindow.Initialize(picker, _hwnd);

            var file = await picker.PickSingleFileAsync();
            if (file != null)
            {
                NewAppPathBox.Text = file.Path;
                if (string.IsNullOrWhiteSpace(NewAppNameBox.Text))
                    NewAppNameBox.Text = Path.GetFileNameWithoutExtension(file.Path);
            }
        }
        catch { }
    }

    private void AddAppBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.NewAppName = NewAppNameBox.Text;
        _vm.NewAppPath = NewAppPathBox.Text;
        _vm.AddPinnedApp();
        NewAppNameBox.Text = string.Empty;
        NewAppPathBox.Text = string.Empty;
        StatusBannerText.Text = _vm.StatusBanner;
    }

    private void RemoveAppBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is PinnedApp app)
        {
            _vm.RemovePinnedApp(app);
            StatusBannerText.Text = _vm.StatusBanner;
        }
    }

    private void TestUsbNotificationBtn_Click(object sender, RoutedEventArgs e)
    {
        _usbToast.ShowNotification(new UsbDeviceEventInfo(
            IsConnected: true,
            DeviceName: "Pen Drive USB (D:\\ • 28,4 GB livres)",
            Subtitle: "Unidade removível pronta em D:\\",
            DriveRootPath: null,
            Timestamp: DateTime.Now));
        if (NotifyUsbSoundSwitch.IsOn)
        {
            var pack = (MascotSoundPack)Math.Clamp(MascotSoundPackCombo.SelectedIndex, 0, 11);
            _mascotSound.Play(MascotSoundKind.Chirp, true, pack);
        }
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        PullControlsToViewModel();
        _vm.SaveAll();
        StatusBannerText.Text = _vm.StatusBanner;
    }

    private void ResetBtn_Click(object sender, RoutedEventArgs e)
    {
        _vm.ResetDefaults();
        PopulateControlsFromViewModel();
    }
}


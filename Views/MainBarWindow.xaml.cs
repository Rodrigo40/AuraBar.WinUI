using System.Globalization;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using AuraBar.WinUI.Services;
using AuraBar.WinUI.ViewModels;
using AuraBar.WinUI.Views.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace AuraBar.WinUI.Views;

/// <summary>
/// Janela principal modular da RRZC BAR (WinUI 3):
/// - Todos os módulos são reorganizáveis e reposicionáveis livremente (BarModuleOrder)
/// - Ícones de ações rápidas estilo barra limpa (Volume %, Bateria %, Energia, Terminal, Wi-Fi, Bluetooth, Lixeira, etc.)
/// - Estilos configuráveis de borda, contornos, espaçamento, tipo e tema de cor dos ícones
/// - Gaveta de Aplicativos (⊞) + Dock rolável com setas + Robô Vivo ao minimizar
/// </summary>
public sealed partial class MainBarWindow : Window
{
    private readonly IServiceProvider _services;
    private readonly ISettingsService _settings;
    private readonly IWindowManagerService _windowManager;
    private readonly ISystemControlService _systemControl;
    private readonly IThemeService _themeService;
    private readonly IIconService _iconService;
    private readonly MediaControlService _mediaService;
    private readonly ISearchService _searchService;
    private readonly GlobalHotkeyService _hotkeys;
    private readonly TimerService _timerService;
    private readonly ClipboardHistoryService _clipboardService;
    private readonly NaturalVoiceService _naturalVoice;
    private readonly ScreenReaderOcrService _screenOcr;
    private readonly VoiceCommandService _voiceCommands;
    private readonly UsbDeviceMonitorService _usbMonitor;
    private readonly MascotSoundSynthesizer _mascotSound;
    private readonly IAiClientService _aiClient;
    private readonly MainBarViewModel _vm;

    private readonly List<DockIconControl> _dockIcons = [];
    private readonly DispatcherQueueTimer _telemetryTimer;
    private readonly DispatcherQueueTimer _autoHideTimer;
    private readonly DispatcherQueueTimer _maximizedWatchTimer;

    private DockIconControl? _activeDockIcon;
    private bool _isAutoHidden;
    private bool _isHiddenByMaximized;
    private bool _isPointerInsideBar;
    private bool _isDraggingBar;
    private bool _dockPhysicsHooked;
    private bool _telemetryBusy;
    private bool _powerSaverActive;
    private bool _inlineTrayExpanded;

    // Referências vivas para ícones dinâmicos de ações rápidas
    private TextBlock? _qaVolumeText;
    private FontIcon? _qaVolumeIcon;
    private TextBlock? _qaBatteryText;
    private FontIcon? _qaBatteryIcon;
    private FontIcon? _qaMicIcon;
    private FontIcon? _qaDarkIcon;
    private FontIcon? _qaWifiIcon;
    private FontIcon? _qaBluetoothIcon;
    private FontIcon? _qaAirplaneIcon;
    private FontIcon? _qaCameraIcon;
    private TextBlock? _qaTimerText;
    private FontIcon? _qaTimerIcon;
    private Button? _qaMediaBtn;

    private SettingsWindow? _settingsWindow;
    private ControlCenterWindow? _controlCenterWindow;
    private SearchFlyoutWindow? _searchWindow;
    private AiFlyoutWindow? _aiWindow;
    private InstalledAppsPickerWindow? _installedAppsWindow;
    private TimerFlyoutWindow? _timerWindow;
    private ClipboardFlyoutWindow? _clipboardWindow;
    private VoiceAssistantWindow? _voiceWindow;
    private AppDrawerWindow? _appDrawerWindow;
    private UsbNotificationWindow? _usbToastWindow;
    private MascotBubbleWindow? _mascotWindow;
    private bool _isMinimizedToMascot;

    public MainBarWindow(
        IServiceProvider services,
        ISettingsService settings,
        IWindowManagerService windowManager,
        ISystemControlService systemControl,
        IThemeService themeService,
        IIconService iconService,
        MediaControlService mediaService,
        ISearchService searchService,
        GlobalHotkeyService hotkeys,
        TimerService timerService,
        ClipboardHistoryService clipboardService,
        NaturalVoiceService naturalVoice,
        ScreenReaderOcrService screenOcr,
        VoiceCommandService voiceCommands,
        UsbDeviceMonitorService usbMonitor,
        MascotSoundSynthesizer mascotSound,
        IAiClientService aiClient,
        MainBarViewModel viewModel)
    {
        InitializeComponent();
        _services = services;
        _settings = settings;
        _windowManager = windowManager;
        _systemControl = systemControl;
        _themeService = themeService;
        _iconService = iconService;
        _mediaService = mediaService;
        _searchService = searchService;
        _hotkeys = hotkeys;
        _timerService = timerService;
        _clipboardService = clipboardService;
        _naturalVoice = naturalVoice;
        _screenOcr = screenOcr;
        _voiceCommands = voiceCommands;
        _usbMonitor = usbMonitor;
        _mascotSound = mascotSound;
        _aiClient = aiClient;
        _vm = viewModel;

        _usbMonitor.UsbEventOccurred += info => DispatcherQueue.TryEnqueue(() => HandleUsbDeviceEvent(info));
        _usbMonitor.Start();

        _voiceCommands.ReadFullScreenRequested += () => DispatcherQueue.TryEnqueue(() => _ = ReadFullScreenWithVoiceAsync());
        _voiceCommands.SelectScreenModeRequested += mode => DispatcherQueue.TryEnqueue(() =>
        {
            ScreenSelectionAction? act = mode switch
            {
                "read" => ScreenSelectionAction.Read,
                "search" => ScreenSelectionAction.Search,
                "guess" => ScreenSelectionAction.Guess,
                _ => null
            };
            StartScreenSelection(act);
        });
        _voiceCommands.WebSearchRequested += q => DispatcherQueue.TryEnqueue(() => LaunchWebSearch(q));
        _voiceCommands.OpenAppDrawerRequested += () => DispatcherQueue.TryEnqueue(() =>
            ShowAppDrawerFlyout(AppDrawerBtn.Visibility == Visibility.Visible ? AppDrawerBtn : RootGrid));

        _windowManager.InitializeMainWindow(this);
        _hotkeys.Attach(_windowManager.MainHwnd);
        _hotkeys.HotkeyPressed += action => DispatcherQueue.TryEnqueue(() => HandleGlobalHotkey(action));

        _timerService.AttachDispatcher(DispatcherQueue);
        _timerService.StateChanged += snap => DispatcherQueue.TryEnqueue(() => UpdateBarTimerIndicator(snap));
        _clipboardService.AttachDispatcher(DispatcherQueue);
        MarqueeTicker.BindViewModel(_vm.Marquee);
        NeonBorder.AttachAudioSampler(() => _systemControl.ReadAudioPeakLevel());

        _vm.DockAppsChanged += () => DispatcherQueue.TryEnqueue(RebuildDockIcons);
        _vm.OpenSettingsRequested += () => DispatcherQueue.TryEnqueue(() => OpenSettingsWindow());
        _vm.ToggleControlCenterRequested += () => DispatcherQueue.TryEnqueue(ToggleControlCenterWindow);
        _vm.ToggleSearchRequested += () => DispatcherQueue.TryEnqueue(ToggleSearchWindow);
        _vm.OpenAiRequested += prompt => DispatcherQueue.TryEnqueue(() => OpenAiWindow(prompt));

        _settings.SettingsChanged += cfg => DispatcherQueue.TryEnqueue(() => ApplySettings(cfg));
        _themeService.ThemeApplied += _ => DispatcherQueue.TryEnqueue(SyncNeonAndThemeVisuals);

        _searchService.EnsureIndexedAsync();
        _searchService.AskAiRequested += prompt => DispatcherQueue.TryEnqueue(() => OpenAiWindow(prompt));
        _searchService.OpenSettingsRequested += () => DispatcherQueue.TryEnqueue(() => OpenSettingsWindow());
        _searchService.ToggleControlCenterRequested += () => DispatcherQueue.TryEnqueue(ToggleControlCenterWindow);

        _telemetryTimer = DispatcherQueue.CreateTimer();
        _telemetryTimer.Interval = TimeSpan.FromSeconds(1.0);
        _telemetryTimer.Tick += async (_, _) =>
        {
            _vm.RefreshClockOnly();
            ClockTextBlock.Text = _vm.ClockText;

            if (_telemetryBusy) return;
            _telemetryBusy = true;
            try
            {
                await _vm.RefreshTelemetryAndClockAsync();
                CpuValText.Text = $"{_vm.CpuPercent}%";
                RamValText.Text = $"{_vm.RamPercent}%";
                await RefreshMediaPillAsync();
                UpdateQuickActionLiveVisuals();
            }
            finally
            {
                _telemetryBusy = false;
            }
        };

        _autoHideTimer = DispatcherQueue.CreateTimer();
        _autoHideTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(350, _settings.Current.AutoHideDelayMs));
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            if (_settings.Current.AutoHide && !_isDraggingBar && !HasOpenPopup())
            {
                _isAutoHidden = true;
                _windowManager.SetAutoHidden(true, _settings.Current);
            }
        };

        _maximizedWatchTimer = DispatcherQueue.CreateTimer();
        _maximizedWatchTimer.Interval = TimeSpan.FromMilliseconds(280);
        _maximizedWatchTimer.Tick += (_, _) => CheckMaximizedAppAutoHide();
        _maximizedWatchTimer.Start();

        Closed += OnMainWindowClosed;

        _themeService.Apply(_settings.Current);
        ApplySettings(_settings.Current);
        _vm.RefreshClockOnly();
        ClockTextBlock.Text = _vm.ClockText;
        _ = _vm.RefreshTelemetryAndClockAsync().ContinueWith(_ => DispatcherQueue.TryEnqueue(() =>
        {
            CpuValText.Text = $"{_vm.CpuPercent}%";
            RamValText.Text = $"{_vm.RamPercent}%";
            UpdateQuickActionLiveVisuals();
        }));
        _ = _vm.RefreshFullControlStateAsync().ContinueWith(_ => DispatcherQueue.TryEnqueue(UpdateQuickActionLiveVisuals));
        _ = RefreshMediaPillAsync();
        _telemetryTimer.Start();
    }

    private void OnMainWindowClosed(object sender, WindowEventArgs args)
    {
        if (_dockPhysicsHooked)
        {
            CompositionTarget.Rendering -= OnDockPhysicsFrame;
            _dockPhysicsHooked = false;
        }
        _telemetryTimer.Stop();
        _autoHideTimer.Stop();
        _maximizedWatchTimer.Stop();
        _hotkeys.Dispose();
        _windowManager.Shutdown();

        if (_controlCenterWindow != null) { _controlCenterWindow.AllowRealClose = true; _controlCenterWindow.Close(); }
        if (_timerWindow != null) { _timerWindow.AllowRealClose = true; _timerWindow.Close(); }
        if (_clipboardWindow != null) { _clipboardWindow.AllowRealClose = true; _clipboardWindow.Close(); }
        if (_voiceWindow != null) { _voiceWindow.AllowRealClose = true; _voiceWindow.Close(); }
        if (_appDrawerWindow != null) { _appDrawerWindow.AllowRealClose = true; _appDrawerWindow.Close(); }
        if (_usbToastWindow != null) { _usbToastWindow.AllowRealClose = true; _usbToastWindow.Close(); }
        _usbMonitor.Dispose();
        _settingsWindow?.Close();
        _searchWindow?.Close();
        _aiWindow?.Close();
        _installedAppsWindow?.Close();
        _mascotWindow?.Close();
        _naturalVoice.Dispose();
        _services.GetService<MascotSoundSynthesizer>()?.Dispose();
    }

    #region Aplicação de Configurações, Layout Modular Reordenável, Estilos de Ícones & Temas

    private void ApplySettings(AppSettings cfg)
    {
        var theme = ThemeProfile.GetById(cfg.ThemeId);
        RootGrid.RequestedTheme = theme.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;

        _windowManager.ApplyBackdrop(this, cfg.Backdrop, theme.IsLightTheme);
        if (!_isMinimizedToMascot)
            _windowManager.ApplyBarLayout(cfg);

        var cr = new CornerRadius(Math.Clamp(cfg.CornerRadius, 0, 32));
        GlassSurface.CornerRadius = cr;
        SpecularSheen.CornerRadius = new CornerRadius(cr.TopLeft, cr.TopRight, 6, 6);
        SpecularSheen.Visibility = cfg.ShowSpecularSheen ? Visibility.Visible : Visibility.Collapsed;

        // Visibilidade individual de cada módulo (garante apenas UMA lista de apps na barra — sem duplicação!)
        bool marqueeOnly = cfg.MarqueeOnlyMode;
        bool vertical = cfg.Position is DockEdge.Left or DockEdge.Right;
        bool showDockInline = cfg.ShowDock && !marqueeOnly && !cfg.CollapseAppsToDrawer;
        bool hasVisibleBarApps = showDockInline && cfg.PinnedApps.Any(a => a.ShowOnBar);
        bool showLeftCollapsibleTray = cfg.ShowDock && !marqueeOnly && cfg.CollapseAppsToDrawer && !vertical;
        bool hasDrawerInQuickActions = cfg.ShowQuickToggles && cfg.QuickActionIds != null &&
            cfg.QuickActionIds.Any(id => id.Equals("appdrawer", StringComparison.OrdinalIgnoreCase));

        LeftActionsModule.Visibility = (!marqueeOnly && cfg.ShowLeftQuickActions && ((cfg.LeftQuickActionIds?.Count ?? 0) > 0 || showLeftCollapsibleTray))
            ? Visibility.Visible : Visibility.Collapsed;
        InlineTrayToggleBtn.Visibility = showLeftCollapsibleTray ? Visibility.Visible : Visibility.Collapsed;
        if (!showLeftCollapsibleTray)
        {
            _inlineTrayExpanded = false;
            InlineTrayScroller.Visibility = Visibility.Collapsed;
            InlineTrayToggleIcon.Glyph = "\uE76B";
            InlineTrayToggleBtn.Background = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
        }

        PowerModuleBtn.Visibility = (!marqueeOnly && cfg.ShowPowerButton) ? Visibility.Visible : Visibility.Collapsed;
        DragHandle.Visibility = (cfg.ShowDragHandle || marqueeOnly) ? Visibility.Visible : Visibility.Collapsed;
        BrandButton.Visibility = (cfg.ShowBrandButton || marqueeOnly) ? Visibility.Visible : Visibility.Collapsed;
        AppDrawerBtn.Visibility = (cfg.ShowAppDrawerButton && !marqueeOnly && !hasDrawerInQuickActions) ? Visibility.Visible : Visibility.Collapsed;
        DockModule.Visibility = showDockInline ? Visibility.Visible : Visibility.Collapsed;
        DockScrollViewer.Visibility = hasVisibleBarApps ? Visibility.Visible : Visibility.Collapsed;
        AddAppButton.Visibility = showDockInline ? Visibility.Visible : Visibility.Collapsed;
        if (marqueeOnly || !hasVisibleBarApps)
        {
            DockScrollLeftBtn.Visibility = Visibility.Collapsed;
            DockScrollRightBtn.Visibility = Visibility.Collapsed;
            DockOverflowBtn.Visibility = Visibility.Collapsed;
        }

        MarqueeTicker.Visibility = (marqueeOnly || (cfg.ShowMarquee && !vertical)) ? Visibility.Visible : Visibility.Collapsed;
        QuickActionsModule.Visibility = (!marqueeOnly && cfg.ShowQuickToggles && cfg.QuickActionIds.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        SearchPillBtn.Visibility = (!marqueeOnly && cfg.ShowSearchButton) ? Visibility.Visible : Visibility.Collapsed;
        AiPillBtn.Visibility = (!marqueeOnly && cfg.ShowAiButton) ? Visibility.Visible : Visibility.Collapsed;
        StatsBadge.Visibility = (!marqueeOnly && cfg.ShowSystemStats && !vertical) ? Visibility.Visible : Visibility.Collapsed;
        ClockTextBlock.Visibility = (!marqueeOnly && cfg.ShowClock) ? Visibility.Visible : Visibility.Collapsed;
        ControlsModule.Visibility = (cfg.ShowBarControls || marqueeOnly) ? Visibility.Visible : Visibility.Collapsed;
        LockPositionBtn.Visibility = (!cfg.CompactRightChevronOnly || marqueeOnly) ? Visibility.Visible : Visibility.Collapsed;
        SettingsBtn.Visibility = (!cfg.CompactRightChevronOnly || marqueeOnly) ? Visibility.Visible : Visibility.Collapsed;
        MinimizeBtn.Visibility = cfg.MascotEnabled ? Visibility.Visible : Visibility.Collapsed;

        // Reaplica atalhos globais de teclado
        _hotkeys.ApplySettings(cfg);

        LockIcon.Glyph = cfg.IsPositionLocked ? "\uE72E" : "\uE785";
        DragHandle.Opacity = cfg.IsPositionLocked ? 0.35 : 0.95;

        // Reorganização completa dos módulos conforme BarModuleOrder + orientação
        ApplyModularLayout(vertical, cfg);

        // Auto-Hide timer e estado de ocultamento por janela maximizada
        if (!cfg.HideWhenAppMaximized && _isHiddenByMaximized && !_isMinimizedToMascot)
        {
            _isHiddenByMaximized = false;
            _windowManager.SetBarMaximizedHidden(false, cfg);
        }

        _autoHideTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(350, cfg.AutoHideDelayMs));
        if (!cfg.AutoHide && _isAutoHidden)
        {
            _isAutoHidden = false;
            _windowManager.SetAutoHidden(false, cfg);
        }

        SyncNeonAndThemeVisuals();
        ApplyIconVisualStyling(cfg);
        RebuildQuickActionsBar(cfg);
        RebuildDockIcons();
        UpdateQuickActionLiveVisuals();
    }

    private FrameworkElement? ResolveModuleElement(string moduleId) => moduleId.ToLowerInvariant() switch
    {
        "leftactions" => LeftActionsModule,
        "drag" => DragHandle,
        "brand" => BrandButton,
        "drawer" => AppDrawerBtn,
        "dock" => DockModule,
        "media" => MediaPillModule,
        "marquee" => MarqueeTicker,
        "power" => PowerModuleBtn,
        "quickactions" => QuickActionsModule,
        "search" => SearchPillBtn,
        "ai" => AiPillBtn,
        "stats" => StatsBadge,
        "clock" => ClockTextBlock,
        "controls" => ControlsModule,
        _ => null
    };

    private static List<string> NormalizeModuleOrder(List<string>? raw)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (raw != null)
        {
            foreach (var id in raw)
            {
                if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                    result.Add(id.ToLowerInvariant());
            }
        }
        foreach (var (id, _) in AppSettings.AllBarModulesCatalog)
        {
            if (seen.Add(id))
                result.Add(id);
        }
        return result;
    }

    private void ApplyModularLayout(bool vertical, AppSettings cfg)
    {
        var order = NormalizeModuleOrder(cfg.BarModuleOrder);
        double secSpacing = Math.Clamp(cfg.BarSectionSpacing, 2, 24);
        double iconSpacing = Math.Clamp(cfg.IconSpacing, 2, 22);

        ContentLayoutGrid.RowDefinitions.Clear();
        ContentLayoutGrid.ColumnDefinitions.Clear();

        if (vertical)
        {
            ContentLayoutGrid.Margin = new Thickness(0, 10, 0, 10);
            ContentLayoutGrid.RowSpacing = secSpacing;
            ContentLayoutGrid.ColumnSpacing = 0;

            for (int i = 0; i < order.Count; i++)
            {
                var el = ResolveModuleElement(order[i]);
                if (el == null) continue;
                bool isStar = order[i] == "marquee" && el.Visibility == Visibility.Visible;
                ContentLayoutGrid.RowDefinitions.Add(new RowDefinition
                {
                    Height = isStar ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
                });
                Grid.SetRow(el, ContentLayoutGrid.RowDefinitions.Count - 1);
                Grid.SetColumn(el, 0);
                Grid.SetColumnSpan(el, 1);
                Grid.SetRowSpan(el, 1);
            }

            DockModule.Orientation = Orientation.Vertical;
            DockPanelHost.Orientation = Orientation.Vertical;
            DockPanelHost.Spacing = iconSpacing;
            LeftActionsModule.Orientation = Orientation.Vertical;
            LeftActionsModule.Spacing = iconSpacing;
            LeftQuickActionsHost.Orientation = Orientation.Vertical;
            LeftQuickActionsHost.Spacing = iconSpacing;
            QuickActionsModule.Orientation = Orientation.Vertical;
            QuickActionsModule.Spacing = iconSpacing;
            ControlsModule.Orientation = Orientation.Vertical;
            ControlsModule.Spacing = Math.Max(2, iconSpacing * 0.75);

            DockScrollViewer.HorizontalScrollMode = ScrollMode.Disabled;
            DockScrollViewer.VerticalScrollMode = ScrollMode.Enabled;
            DockScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            DockScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            DockScrollViewer.MaxWidth = double.PositiveInfinity;
            DockScrollLeftIcon.Glyph = "\uE70E";
            DockScrollRightIcon.Glyph = "\uE70D";
            DockOverflowIcon.Glyph = cfg.Position == DockEdge.Right ? "\uE76B" : "\uE76C";
            BarScrollViewer.HorizontalScrollMode = ScrollMode.Disabled;
            BarScrollViewer.VerticalScrollMode = ScrollMode.Enabled;
            BarScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            BarScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;

            DragHandle.Width = 32; DragHandle.Height = 20;
            SearchLabel.Visibility = Visibility.Collapsed;
            AiLabel.Visibility = Visibility.Collapsed;
            SearchPillBtn.Width = 32; SearchPillBtn.Padding = new Thickness(0);
            AiPillBtn.Width = 32; AiPillBtn.Padding = new Thickness(0);
            return;
        }

        // Modo Horizontal — suporta reposicionamento completo de TODOS os módulos + Faixa Superior/Inferior do Letreiro
        ContentLayoutGrid.Margin = new Thickness(12, 0, 12, 0);
        ContentLayoutGrid.ColumnSpacing = secSpacing;
        ContentLayoutGrid.RowSpacing = 0;

        bool stackedTop = cfg.ShowMarquee && !cfg.MarqueeOnlyMode && cfg.MarqueePlacement == MarqueePlacement.TopBand;
        bool stackedBottom = cfg.ShowMarquee && !cfg.MarqueeOnlyMode && cfg.MarqueePlacement == MarqueePlacement.BottomBand;

        int mainRow = 0;
        if (stackedTop || stackedBottom)
        {
            ContentLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = stackedTop ? new GridLength(30) : new GridLength(1, GridUnitType.Star) });
            ContentLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = stackedBottom ? new GridLength(30) : new GridLength(1, GridUnitType.Star) });
            mainRow = stackedTop ? 1 : 0;
        }
        else
        {
            ContentLayoutGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }

        // Respeita overrides explícitos de Left/Right do Letreiro caso o usuário tenha trocado pela aba Letreiro
        var effectiveOrder = order.ToList();
        if (!stackedTop && !stackedBottom && !cfg.MarqueeOnlyMode)
        {
            if (cfg.MarqueePlacement == MarqueePlacement.Left)
            {
                effectiveOrder.Remove("marquee");
                effectiveOrder.Insert(0, "marquee");
            }
            else if (cfg.MarqueePlacement == MarqueePlacement.Right)
            {
                effectiveOrder.Remove("marquee");
                effectiveOrder.Add("marquee");
            }
        }

        bool marqueeInlineVisible = !stackedTop && !stackedBottom && MarqueeTicker.Visibility == Visibility.Visible;
        int colIdx = 0;
        bool addedSpacer = false;

        foreach (var id in effectiveOrder)
        {
            if (id == "marquee" && (stackedTop || stackedBottom))
                continue;

            var el = ResolveModuleElement(id);
            if (el == null) continue;

            // Insere coluna elástica central automaticamente entre o bloco esquerdo/mídia e o bloco central/direito
            if (!marqueeInlineVisible && !addedSpacer && (id == "power" || id == "stats" || id == "clock" || id == "quickactions" || id == "controls"))
            {
                ContentLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                colIdx++;
                addedSpacer = true;
            }

            bool isStarCol = id == "marquee" && marqueeInlineVisible;
            ContentLayoutGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = isStarCol ? new GridLength(1, GridUnitType.Star) : GridLength.Auto
            });

            Grid.SetRow(el, mainRow);
            Grid.SetColumn(el, colIdx);
            Grid.SetColumnSpan(el, 1);
            Grid.SetRowSpan(el, 1);
            colIdx++;
        }

        if (stackedTop || stackedBottom)
        {
            int marqueeRow = stackedTop ? 0 : 1;
            Grid.SetRow(MarqueeTicker, marqueeRow);
            Grid.SetColumn(MarqueeTicker, 0);
            Grid.SetColumnSpan(MarqueeTicker, Math.Max(1, ContentLayoutGrid.ColumnDefinitions.Count));
            MarqueeTicker.Margin = new Thickness(4, 2, 4, 2);
        }
        else
        {
            MarqueeTicker.Margin = new Thickness(6, 0, 6, 0);
        }

        DockModule.Orientation = Orientation.Horizontal;
        DockPanelHost.Orientation = Orientation.Horizontal;
        DockPanelHost.Spacing = iconSpacing;
        LeftActionsModule.Orientation = Orientation.Horizontal;
        LeftActionsModule.Spacing = Math.Max(6, iconSpacing);
        LeftQuickActionsHost.Orientation = Orientation.Horizontal;
        LeftQuickActionsHost.Spacing = iconSpacing;
        QuickActionsModule.Orientation = Orientation.Horizontal;
        QuickActionsModule.Spacing = iconSpacing;
        ControlsModule.Orientation = Orientation.Horizontal;
        ControlsModule.Spacing = Math.Max(2, iconSpacing * 0.75);

        DockScrollViewer.HorizontalScrollMode = ScrollMode.Enabled;
        DockScrollViewer.VerticalScrollMode = ScrollMode.Disabled;
        DockScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        DockScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        DockScrollViewer.MaxHeight = double.PositiveInfinity;
        DockScrollLeftIcon.Glyph = "\uE76B";
        DockScrollRightIcon.Glyph = "\uE76C";
        DockOverflowIcon.Glyph = cfg.Position == DockEdge.Bottom ? "\uE70E" : "\uE70D";
        BarScrollViewer.HorizontalScrollMode = ScrollMode.Enabled;
        BarScrollViewer.VerticalScrollMode = ScrollMode.Disabled;
        BarScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        BarScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;

        DragHandle.Width = 20; DragHandle.Height = 32;
        SearchLabel.Visibility = cfg.IconContainerStyle == IconContainerStyle.CleanFloating ? Visibility.Collapsed : Visibility.Visible;
        AiLabel.Visibility = cfg.IconContainerStyle == IconContainerStyle.CleanFloating ? Visibility.Collapsed : Visibility.Visible;
        SearchPillBtn.Width = cfg.IconContainerStyle == IconContainerStyle.CleanFloating ? 30 : double.NaN;
        SearchPillBtn.Padding = cfg.IconContainerStyle == IconContainerStyle.CleanFloating ? new Thickness(0) : new Thickness(9, 0, 9, 0);
        AiPillBtn.Width = cfg.IconContainerStyle == IconContainerStyle.CleanFloating ? 30 : double.NaN;
        AiPillBtn.Padding = cfg.IconContainerStyle == IconContainerStyle.CleanFloating ? new Thickness(0) : new Thickness(9, 0, 9, 0);
    }

    private Color ResolveIconTint(AppSettings cfg) => cfg.IconColorTheme switch
    {
        IconColorTheme.PureWhite => Color.FromArgb(255, 248, 250, 252),
        IconColorTheme.Lavender => Color.FromArgb(255, 196, 181, 253),
        IconColorTheme.NeonCyan => Color.FromArgb(255, 0, 229, 255),
        IconColorTheme.EmeraldMint => Color.FromArgb(255, 52, 211, 153),
        IconColorTheme.RosePink => Color.FromArgb(255, 244, 114, 182),
        IconColorTheme.GoldenAmber => Color.FromArgb(255, 251, 191, 36),
        IconColorTheme.CustomHex => _themeService.ParseColor(cfg.CustomIconColorHex, Color.FromArgb(255, 196, 181, 253)),
        _ => _themeService.ParseColor(ThemeProfile.GetById(cfg.ThemeId).MutedForegroundHex, Color.FromArgb(255, 196, 181, 253))
    };

    private (Brush Bg, Brush Border, Thickness BorderThickness, CornerRadius Radius) BuildContainerStyle(AppSettings cfg, Color tint, double defaultSize = 30)
    {
        byte bgAlpha = (byte)Math.Clamp(Math.Round(cfg.IconBackgroundOpacity * 255.0), 0, 160);
        double stroke = Math.Clamp(cfg.IconBorderThickness, 0.0, 2.5);
        double r = cfg.IconContainerStyle == IconContainerStyle.PillSoft
            ? defaultSize / 2.0
            : Math.Clamp(cfg.IconCornerRadius, 0, defaultSize / 2.0);
        var radius = new CornerRadius(Math.Round(r));

        return cfg.IconContainerStyle switch
        {
            IconContainerStyle.CleanFloating => (
                new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)),
                new Thickness(0),
                radius),
            IconContainerStyle.OutlineOnly => (
                new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(145, tint.R, tint.G, tint.B)),
                new Thickness(Math.Max(1.0, stroke)),
                radius),
            IconContainerStyle.NeonGlowFrame => (
                new SolidColorBrush(Color.FromArgb((byte)Math.Min(65, (int)bgAlpha), tint.R, tint.G, tint.B)),
                new SolidColorBrush(Color.FromArgb(210, tint.R, tint.G, tint.B)),
                new Thickness(Math.Max(1.2, stroke)),
                radius),
            _ => (
                new SolidColorBrush(Color.FromArgb(bgAlpha, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(stroke > 0 ? (byte)55 : (byte)0, 255, 255, 255)),
                new Thickness(stroke),
                radius)
        };
    }

    private void ApplyIconVisualStyling(AppSettings cfg)
    {
        Color tint = ResolveIconTint(cfg);
        var tintBrush = new SolidColorBrush(tint);
        var (bg, border, borderT, radius) = BuildContainerStyle(cfg, tint);

        void StyleBtn(Button b, FontIcon icon)
        {
            b.Background = bg;
            b.BorderBrush = border;
            b.BorderThickness = borderT;
            b.CornerRadius = radius;
            icon.Foreground = tintBrush;
        }

        DragHandle.Background = bg;
        DragHandle.BorderBrush = border;
        DragHandle.BorderThickness = borderT;
        DragHandle.CornerRadius = radius;
        DragGripIcon.Foreground = tintBrush;

        StyleBtn(BrandButton, BrandIcon);
        StyleBtn(AppDrawerBtn, AppDrawerIcon);
        StyleBtn(PowerModuleBtn, PowerModuleIcon);
        InlineTrayToggleIcon.Foreground = tintBrush;
        StyleBtn(AddAppButton, AddAppIcon);
        StyleBtn(DockScrollLeftBtn, DockScrollLeftIcon);
        StyleBtn(DockScrollRightBtn, DockScrollRightIcon);
        StyleBtn(DockOverflowBtn, DockOverflowIcon);
        StyleBtn(SearchPillBtn, SearchIcon);
        StyleBtn(AiPillBtn, AiIcon);
        StyleBtn(LockPositionBtn, LockIcon);
        StyleBtn(MinimizeBtn, MinimizeIcon);
        StyleBtn(SettingsBtn, SettingsIcon);

        StatsBadge.Background = bg;
        StatsBadge.BorderBrush = border;
        StatsBadge.BorderThickness = borderT;
        StatsBadge.CornerRadius = radius;
        StatsBadge.Padding = cfg.IconContainerStyle == IconContainerStyle.CleanFloating
            ? new Thickness(4, 2, 4, 2)
            : new Thickness(8, 4, 8, 4);

        MediaPillModule.Background = bg;
        MediaPillModule.BorderBrush = border;
        MediaPillModule.BorderThickness = borderT;
        MediaPillModule.CornerRadius = radius;
        MediaNoteIcon.Foreground = tintBrush;
        MediaPrevIcon.Foreground = tintBrush;
        MediaPlayPauseIcon.Foreground = tintBrush;
        MediaNextIcon.Foreground = tintBrush;
        MediaTitleText.MaxWidth = Math.Clamp(cfg.MediaMaxTitleWidth, 90, 360);
        MediaButtonsPanel.Visibility = cfg.ShowMediaControlButtons ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task RefreshMediaPillAsync()
    {
        var snap = await _mediaService.RefreshAsync();
        var cfg = _settings.Current;
        bool vertical = cfg.Position is DockEdge.Left or DockEdge.Right;

        // O ícone de música só aparece quando há reprodução ativa no sistema
        bool isPlayingNow = snap.HasSession && snap.IsPlaying;
        if (_qaMediaBtn != null)
            _qaMediaBtn.Visibility = (isPlayingNow && !cfg.MarqueeOnlyMode) ? Visibility.Visible : Visibility.Collapsed;

        bool shouldShow = cfg.ShowMediaModuleOnBar
            && !cfg.MarqueeOnlyMode
            && !vertical
            && (isPlayingNow || (!cfg.ShowMediaOnlyWhenPlaying && snap.HasSession));

        MediaPillModule.Visibility = shouldShow ? Visibility.Visible : Visibility.Collapsed;
        if (!shouldShow) return;

        // Evita exibir duas notas musicais (🎵 🎵) quando o ícone rápido da esquerda já está visível
        MediaNoteIcon.Visibility = (_qaMediaBtn != null && _qaMediaBtn.Visibility == Visibility.Visible)
            ? Visibility.Collapsed
            : Visibility.Visible;

        string label = (cfg.ShowMediaArtist && !string.IsNullOrWhiteSpace(snap.Artist))
            ? $"{snap.Title} — {snap.Artist}"
            : snap.Title;
        MediaTitleText.Text = label;
        MediaPlayPauseIcon.Glyph = snap.IsPlaying ? "\uE769" : "\uE768";
        MediaTitleText.MaxWidth = Math.Clamp(cfg.MediaMaxTitleWidth, 90, 360);
        MediaButtonsPanel.Visibility = cfg.ShowMediaControlButtons ? Visibility.Visible : Visibility.Collapsed;
        ToolTipService.SetToolTip(MediaPillModule, $"{label}\nFonte: {snap.SourceApp}");
    }

    private async void MediaPrevBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.PreviousTrackAsync();
        await Task.Delay(180);
        await RefreshMediaPillAsync();
    }

    private async void MediaPlayPauseBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.TogglePlayPauseAsync();
        await Task.Delay(180);
        await RefreshMediaPillAsync();
    }

    private async void MediaNextBtn_Click(object sender, RoutedEventArgs e)
    {
        await _mediaService.NextTrackAsync();
        await Task.Delay(180);
        await RefreshMediaPillAsync();
    }

    private void SyncNeonAndThemeVisuals()
    {
        var cfg = _settings.Current;
        NeonBorder.BorderStyle = cfg.BarBorderStyle;
        NeonBorder.PrimaryColor = _themeService.ParseColor(cfg.BorderPrimaryHex, Color.FromArgb(255, 0, 229, 255));
        NeonBorder.SecondaryColor = _themeService.ParseColor(cfg.BorderSecondaryHex, Color.FromArgb(255, 168, 85, 247));
        NeonBorder.TertiaryColor = _themeService.ParseColor(cfg.BorderTertiaryHex, Color.FromArgb(255, 236, 72, 153));
        NeonBorder.BorderThicknessValue = cfg.BorderThickness;
        NeonBorder.BorderOpacity = cfg.BorderOpacity;
        NeonBorder.CornerRadiusValue = cfg.CornerRadius;
        NeonBorder.AnimationMode = cfg.NeonMode;
        NeonBorder.AnimationSpeed = cfg.NeonSpeed;
        NeonBorder.GlowIntensity = cfg.NeonIntensity;
        NeonBorder.GlowSpread = cfg.BorderGlowSpread;
        NeonBorder.InnerRimOpacity = cfg.BorderInnerRimOpacity;
        NeonBorder.ShowOuterShadow = cfg.BorderShowOuterShadow;
        NeonBorder.ShadowOpacity = cfg.BorderShadowOpacity;
        NeonBorder.EnableMouseSpotlight = cfg.EnableMouseSpotlight;
        NeonBorder.EnableAmbientAurora = cfg.EnableAmbientAurora;
        NeonBorder.AmbientAuroraOpacity = cfg.AmbientAuroraOpacity;

        if (Application.Current.Resources.TryGetValue("AuraSurfaceBrush", out var surfaceObj) && surfaceObj is Brush surfaceBrush)
            GlassSurface.Background = surfaceBrush;
    }

    #endregion

    #region Barra de Ícones de Ações Rápidas (igual à imagem de referência)

    private void RebuildQuickActionsBar(AppSettings cfg)
    {
        LeftQuickActionsHost.Children.Clear();
        QuickActionsModule.Children.Clear();
        _qaVolumeText = null;
        _qaVolumeIcon = null;
        _qaBatteryText = null;
        _qaBatteryIcon = null;
        _qaMicIcon = null;
        _qaDarkIcon = null;
        _qaWifiIcon = null;
        _qaBluetoothIcon = null;
        _qaAirplaneIcon = null;
        _qaCameraIcon = null;
        _qaTimerText = null;
        _qaTimerIcon = null;
        _qaMediaBtn = null;

        var usedLeftIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (cfg.ShowLeftQuickActions && cfg.LeftQuickActionIds != null && cfg.LeftQuickActionIds.Count > 0)
        {
            foreach (var lid in cfg.LeftQuickActionIds)
                usedLeftIds.Add(lid);
            PopulateQuickActionPanel(LeftQuickActionsHost, cfg.LeftQuickActionIds, cfg);
        }

        if (cfg.QuickActionIds != null && cfg.QuickActionIds.Count > 0)
        {
            // Evita duplicar na direita qualquer ícone que já está visível na esquerda (ou energia central)
            var filteredRight = cfg.QuickActionIds
                .Where(id => !usedLeftIds.Contains(id) && !(cfg.ShowPowerButton && id.Equals("power", StringComparison.OrdinalIgnoreCase)))
                .ToList();
            PopulateQuickActionPanel(QuickActionsModule, filteredRight, cfg);
        }

        RebuildInlineLeftTrayApps();
        UpdateBarTimerIndicator(_timerService.Current);
    }

    private void RebuildInlineLeftTrayApps()
    {
        InlineTrayAppsPanel.Children.Clear();
        foreach (var app in _vm.PinnedApps)
        {
            var captured = app;
            var iconSrc = _iconService.GetIcon(captured.TargetPath, captured.UseRealIcon);
            var accent = _themeService.ParseColor(captured.AccentHex, Color.FromArgb(255, 56, 189, 248));

            UIElement visual = iconSrc != null
                ? new Image { Source = iconSrc, Width = 22, Height = 22, Stretch = Stretch.Uniform }
                : new FontIcon { Glyph = string.IsNullOrWhiteSpace(captured.IconGlyph) ? "\uE71D" : captured.IconGlyph, FontSize = 15, Foreground = new SolidColorBrush(accent) };

            var btn = new Button
            {
                Content = visual,
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255)),
                BorderThickness = new Thickness(0)
            };
            ToolTipService.SetToolTip(btn, $"{captured.Name} • Clique para abrir");
            MenuAnimationHelper.AttachInteractiveEffects(btn, () => _settings.Current);
            btn.Click += (_, _) => _vm.LaunchApp(captured);
            btn.RightTapped += (_, args) =>
            {
                var ctx = new MenuFlyout();
                var openMi = new MenuFlyoutItem { Text = $"Abrir {captured.Name}", Icon = new FontIcon { Glyph = "\uE8A7" } };
                openMi.Click += (_, _) => _vm.LaunchApp(captured);
                ctx.Items.Add(openMi);
                var rmMi = new MenuFlyoutItem { Text = "Remover aplicativo", Icon = new FontIcon { Glyph = "\uE74D" } };
                rmMi.Click += (_, _) => _vm.RemovePinnedApp(captured);
                ctx.Items.Add(rmMi);
                ctx.ShowAt(btn, args.GetPosition(btn));
                args.Handled = true;
            };
            InlineTrayAppsPanel.Children.Add(btn);
        }

        // Botão + rápido no final da bandeja inline para adicionar mais apps
        var addMini = new Button
        {
            Content = new FontIcon { Glyph = "\uE710", FontSize = 12, Foreground = new SolidColorBrush(ResolveIconTint(_settings.Current)) },
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(13),
            Background = new SolidColorBrush(Color.FromArgb(35, 196, 181, 253)),
            BorderThickness = new Thickness(0)
        };
        ToolTipService.SetToolTip(addMini, "Adicionar ou remover apps instalados");
        addMini.Click += (_, _) => OpenInstalledAppsPicker();
        InlineTrayAppsPanel.Children.Add(addMini);
    }

    private void InlineTrayToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        _inlineTrayExpanded = !_inlineTrayExpanded;
        InlineTrayScroller.Visibility = _inlineTrayExpanded ? Visibility.Visible : Visibility.Collapsed;
        InlineTrayToggleIcon.Glyph = _inlineTrayExpanded ? "\uE76C" : "\uE76B";
        InlineTrayToggleBtn.Background = new SolidColorBrush(_inlineTrayExpanded
            ? Color.FromArgb(65, 168, 139, 250)
            : Color.FromArgb(0, 255, 255, 255));
        if (_inlineTrayExpanded)
            MenuAnimationHelper.AnimateInlineTrayItems(InlineTrayAppsPanel.Children.ToList(), _settings.Current);
    }

    private void InlineTrayScroller_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int d = e.GetCurrentPoint(InlineTrayScroller).Properties.MouseWheelDelta;
        if (d == 0 || InlineTrayScroller.ScrollableWidth <= 1) return;
        double step = -Math.Sign(d) * 80.0;
        InlineTrayScroller.ChangeView(Math.Clamp(InlineTrayScroller.HorizontalOffset + step, 0, InlineTrayScroller.ScrollableWidth), null, null);
        e.Handled = true;
    }

    private void UpdateBarTimerIndicator(TimerStateSnapshot snap)
    {
        if (_qaTimerText == null || _qaTimerIcon == null) return;
        bool active = snap.IsRunning || snap.IsPaused;
        _qaTimerText.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        _qaTimerText.Text = snap.FormattedText;
        _qaTimerIcon.Foreground = new SolidColorBrush(active
            ? (snap.IsFinalCountdown ? Color.FromArgb(255, 251, 113, 133) : Color.FromArgb(255, 74, 222, 128))
            : ResolveIconTint(_settings.Current));
    }

    private void PopulateQuickActionPanel(StackPanel targetPanel, IEnumerable<string> actionIds, AppSettings cfg)
    {
        Color tint = ResolveIconTint(cfg);
        var tintBrush = new SolidColorBrush(tint);
        var (bg, border, borderT, radius) = BuildContainerStyle(cfg, tint);

        Button MakeActionButton(object content, string tooltip, RoutedEventHandler onClick, double minWidth = 24, Thickness? padding = null)
        {
            var btn = new Button
            {
                Content = content,
                Height = 28,
                MinWidth = minWidth,
                Padding = padding ?? new Thickness(4, 0, 4, 0),
                Background = bg,
                BorderBrush = border,
                BorderThickness = borderT,
                CornerRadius = radius
            };
            ToolTipService.SetToolTip(btn, tooltip);
            MenuAnimationHelper.AttachInteractiveEffects(btn, () => _settings.Current);
            btn.Click += onClick;
            return btn;
        }

        foreach (var rawId in actionIds)
        {
            string id = rawId.ToLowerInvariant();
            switch (id)
            {
                case "volume":
                {
                    _qaVolumeIcon = new FontIcon { Glyph = "\uE767", FontSize = 15, Foreground = tintBrush };
                    _qaVolumeText = new TextBlock { Text = $"{Math.Round(_vm.MasterVolume)}%", FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(_qaVolumeIcon);
                    sp.Children.Add(_qaVolumeText);
                    var btn = MakeActionButton(sp, "Volume • Clique para silenciar • Botão direito: Central de Controle", (_, _) =>
                    {
                        _vm.ToggleMasterMute();
                        UpdateQuickActionLiveVisuals();
                    });
                    btn.RightTapped += (_, args) => { ToggleControlCenterWindow(); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "battery":
                {
                    _qaBatteryIcon = new FontIcon { Glyph = "\uE83F", FontSize = 15, Foreground = new SolidColorBrush(Color.FromArgb(255, 74, 222, 128)) };
                    _qaBatteryText = new TextBlock { Text = $"{_vm.BatteryPercent}%", FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(_qaBatteryIcon);
                    sp.Children.Add(_qaBatteryText);
                    var btn = MakeActionButton(sp, "Clique: alternar Economia de Energia / Equilibrado • Botão direito: Config. Energia", (_, _) =>
                    {
                        _powerSaverActive = !_powerSaverActive;
                        string guid = _powerSaverActive
                            ? "a1841308-3541-4fab-bc81-f71556f20b4a"
                            : "381b4222-f694-41f0-9685-ff5bb260df2e";
                        RunSilentCommand("powercfg.exe", $"/setactive {guid}");
                        UpdateQuickActionLiveVisuals();
                    });
                    btn.RightTapped += (_, args) => { _systemControl.OpenWindowsSettings("powersleep"); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "notifications":
                {
                    var icon = new FontIcon { Glyph = "\uEA8F", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Abrir / Fechar Central de Notificações (Win + N)", (_, _) => SendKeyCombo(NativeMethods.VK_LWIN, NativeMethods.VK_N)));
                    break;
                }

                case "media":
                {
                    var icon = new FontIcon { Glyph = "\uE8D6", FontSize = 15, Foreground = tintBrush };
                    _qaMediaBtn = MakeActionButton(icon, "Reproduzir / Pausar Mídia (visível apenas durante reprodução)", async (_, _) =>
                    {
                        await _mediaService.TogglePlayPauseAsync();
                        await Task.Delay(150);
                        await RefreshMediaPillAsync();
                    });
                    _qaMediaBtn.Visibility = (_mediaService.Current.HasSession && _mediaService.Current.IsPlaying)
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                    targetPanel.Children.Add(_qaMediaBtn);
                    break;
                }

                case "power":
                {
                    var icon = new FontIcon { Glyph = "\uE7E8", FontSize = 15, Foreground = tintBrush };
                    Button? powerBtn = null;
                    powerBtn = MakeActionButton(icon, "Menu de Energia (Bloquear / Suspender / Reiniciar / Desligar)", (_, _) => ShowPowerMenu(powerBtn!));
                    targetPanel.Children.Add(powerBtn);
                    break;
                }

                case "terminal":
                {
                    var icon = new FontIcon { Glyph = "\uE756", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Abrir Terminal", (_, _) => _systemControl.LaunchTarget("wt.exe")));
                    break;
                }

                case "darkmode":
                {
                    _qaDarkIcon = new FontIcon { Glyph = "\uE793", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(_qaDarkIcon, "Alternar Modo Escuro / Claro", (_, _) =>
                    {
                        _vm.ToggleDarkMode();
                        UpdateQuickActionLiveVisuals();
                    }));
                    break;
                }

                case "mic":
                {
                    _qaMicIcon = new FontIcon { Glyph = "\uE720", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(_qaMicIcon, "Alternar Microfone", (_, _) =>
                    {
                        _vm.ToggleMic();
                        UpdateQuickActionLiveVisuals();
                    }));
                    break;
                }

                case "clipboard":
                {
                    var icon = new FontIcon { Glyph = "\uE77F", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Área de Transferência (Histórico & Ações • Ctrl+Alt+V)", (_, _) => ToggleClipboardWindow()));
                    break;
                }

                case "notes":
                {
                    var icon = new FontIcon { Glyph = "\uE70B", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Bloco de Notas", (_, _) => _systemControl.LaunchTarget("notepad.exe")));
                    break;
                }

                case "cloud":
                {
                    var icon = new FontIcon { Glyph = "\uE753", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Abrir OneDrive / Nuvem", (_, _) =>
                    {
                        string od = Environment.GetEnvironmentVariable("OneDrive")
                            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive");
                        _systemControl.LaunchTarget(Directory.Exists(od) ? od : "explorer.exe");
                    }));
                    break;
                }

                case "update":
                {
                    var icon = new FontIcon { Glyph = "\uE895", FontSize = 15, Foreground = tintBrush };
                    var btn = MakeActionButton(icon, "Clique: verificar atualizações em segundo plano • Botão direito: abrir Windows Update", (_, _) =>
                        RunSilentCommand("UsoClient.exe", "StartScan"));
                    btn.RightTapped += (_, args) => { _systemControl.OpenWindowsSettings("windowsupdate"); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "language":
                {
                    string langCode = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToUpperInvariant();
                    var tb = new TextBlock { Text = langCode, FontSize = 12.5, FontWeight = Microsoft.UI.Text.FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
                    var btn = MakeActionButton(tb, $"Clique: alternar idioma do teclado (Win + Espaço) • Botão direito: Config. Idioma", (_, _) =>
                        SendKeyCombo(NativeMethods.VK_LWIN, NativeMethods.VK_SPACE));
                    btn.RightTapped += (_, args) => { _systemControl.OpenWindowsSettings("regionlanguage"); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "wifi":
                {
                    _qaWifiIcon = new FontIcon { Glyph = "\uE701", FontSize = 15, Foreground = tintBrush };
                    var btn = MakeActionButton(_qaWifiIcon, "Clique: ativar / desativar Wi-Fi diretamente • Botão direito: Config. Wi-Fi", async (_, _) =>
                    {
                        await _vm.ToggleWifiAsync();
                        UpdateQuickActionLiveVisuals();
                    });
                    btn.RightTapped += (_, args) => { _systemControl.OpenWindowsSettings("network-wifi"); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "bluetooth":
                {
                    _qaBluetoothIcon = new FontIcon { Glyph = "\uE702", FontSize = 15, Foreground = tintBrush };
                    var btn = MakeActionButton(_qaBluetoothIcon, "Clique: ativar / desativar Bluetooth diretamente • Botão direito: Config. Bluetooth", async (_, _) =>
                    {
                        await _vm.ToggleBluetoothAsync();
                        UpdateQuickActionLiveVisuals();
                    });
                    btn.RightTapped += (_, args) => { _systemControl.OpenWindowsSettings("bluetooth"); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "airplane":
                {
                    _qaAirplaneIcon = new FontIcon { Glyph = "\uE709", FontSize = 15, Foreground = tintBrush };
                    var btn = MakeActionButton(_qaAirplaneIcon, "Clique: ativar / desativar Modo Avião (Wi-Fi + Bluetooth) • Botão direito: Config. Rede", async (_, _) =>
                    {
                        await _vm.ToggleAirplaneDirectAsync();
                        UpdateQuickActionLiveVisuals();
                    });
                    btn.RightTapped += (_, args) => { _systemControl.OpenWindowsSettings("network-airplanemode"); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "screenshot":
                {
                    _qaCameraIcon = new FontIcon { Glyph = "\uE722", FontSize = 15, Foreground = tintBrush };
                    var btn = MakeActionButton(_qaCameraIcon, "Clique: Captura de Tela imediata • Botão direito: alternar privacidade da Câmera", (_, _) => _vm.CaptureScreen());
                    btn.RightTapped += (_, args) =>
                    {
                        _vm.ToggleCamera();
                        UpdateQuickActionLiveVisuals();
                        args.Handled = true;
                    };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "appdrawer":
                {
                    var icon = new FontIcon { Glyph = "\uF0E2", FontSize = 15, Foreground = tintBrush };
                    Button? drawerBtn = null;
                    drawerBtn = MakeActionButton(icon, "Gaveta de Aplicativos (⊞) • Clique para ver todos os apps", (_, _) => ShowAppDrawerFlyout(drawerBtn!));
                    targetPanel.Children.Add(drawerBtn);
                    break;
                }

                case "timer":
                {
                    _qaTimerIcon = new FontIcon { Glyph = "\uE916", FontSize = 15, Foreground = tintBrush };
                    _qaTimerText = new TextBlock { Text = "", FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
                    var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                    sp.Children.Add(_qaTimerIcon);
                    sp.Children.Add(_qaTimerText);
                    targetPanel.Children.Add(MakeActionButton(sp, "Timer, Cronômetro, Pomodoro & Alarmes (Ctrl+Alt+T)", (_, _) => ToggleTimerWindow()));
                    break;
                }

                case "trash":
                {
                    var icon = new FontIcon { Glyph = "\uE74D", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Abrir Lixeira", (_, _) => _systemControl.LaunchTarget("shell:RecycleBinFolder")));
                    break;
                }

                case "explorer":
                {
                    var icon = new FontIcon { Glyph = "\uE8B7", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Explorador de Arquivos", (_, _) => _systemControl.LaunchTarget("explorer.exe")));
                    break;
                }

                case "pictures":
                {
                    var icon = new FontIcon { Glyph = "\uE91B", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Pasta Imagens", (_, _) =>
                    {
                        string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                        _systemControl.LaunchTarget(Directory.Exists(pics) ? pics : "explorer.exe");
                    }));
                    break;
                }

                case "screenread":
                {
                    var icon = new FontIcon { Glyph = "\uE767", FontSize = 15, Foreground = tintBrush };
                    var btn = MakeActionButton(icon, "Clique: Selecionar no Ecrã (Ler / Pesquisar / Adivinhar) • Botão direito: Ler Ecrã Inteiro", (_, _) => StartScreenSelection(null));
                    btn.RightTapped += (_, args) => { _ = ReadFullScreenWithVoiceAsync(); args.Handled = true; };
                    targetPanel.Children.Add(btn);
                    break;
                }

                case "voice":
                {
                    var icon = new FontIcon { Glyph = "\uE720", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Comandos de Voz, Leitor de Ecrã & IA Falada (Ctrl+Alt+F)", (_, _) => OpenVoiceAssistantWindow(autoListen: true)));
                    break;
                }

                case "controlcenter":
                {
                    var icon = new FontIcon { Glyph = "\uE9E9", FontSize = 15, Foreground = tintBrush };
                    targetPanel.Children.Add(MakeActionButton(icon, "Central de Controle", (_, _) => ToggleControlCenterWindow()));
                    break;
                }
            }
        }
    }

    private void PowerModuleBtn_Click(object sender, RoutedEventArgs e) => ShowPowerMenu(PowerModuleBtn);

    private void HandleGlobalHotkey(GlobalHotkeyAction action)
    {
        switch (action)
        {
            case GlobalHotkeyAction.Search:
                ToggleSearchWindow();
                break;
            case GlobalHotkeyAction.Ai:
                OpenAiWindow(null);
                break;
            case GlobalHotkeyAction.AppDrawer:
                if (_isMinimizedToMascot) RestoreFromMascot();
                ShowAppDrawerFlyout(AppDrawerBtn.Visibility == Visibility.Visible ? AppDrawerBtn : RootGrid);
                break;
            case GlobalHotkeyAction.ControlCenter:
                ToggleControlCenterWindow();
                break;
            case GlobalHotkeyAction.ToggleMinimize:
                if (_isMinimizedToMascot) RestoreFromMascot();
                else MinimizeToMascot();
                break;
            case GlobalHotkeyAction.Settings:
                OpenSettingsWindow();
                break;
            case GlobalHotkeyAction.MediaPlayPause:
                _ = _mediaService.TogglePlayPauseAsync();
                break;
            case GlobalHotkeyAction.ToggleDarkMode:
                _vm.ToggleDarkMode();
                UpdateQuickActionLiveVisuals();
                break;
            case GlobalHotkeyAction.ToggleMic:
                _vm.ToggleMic();
                UpdateQuickActionLiveVisuals();
                break;
            case GlobalHotkeyAction.Screenshot:
                _vm.CaptureScreen();
                break;
            case GlobalHotkeyAction.Clipboard:
                ToggleClipboardWindow();
                break;
            case GlobalHotkeyAction.Timer:
                ToggleTimerWindow();
                break;
            case GlobalHotkeyAction.ScreenSelect:
                StartScreenSelection(null);
                break;
            case GlobalHotkeyAction.ReadFullScreen:
                _ = ReadFullScreenWithVoiceAsync();
                break;
            case GlobalHotkeyAction.VoiceCommand:
                OpenVoiceAssistantWindow(autoListen: true);
                break;
        }
    }

    private void UpdateQuickActionLiveVisuals()
    {
        Color tint = ResolveIconTint(_settings.Current);

        if (_qaVolumeIcon != null && _qaVolumeText != null)
        {
            _qaVolumeIcon.Glyph = _vm.MasterMuted ? "\uE74F" : "\uE767";
            _qaVolumeIcon.Foreground = new SolidColorBrush(_vm.MasterMuted ? Color.FromArgb(255, 251, 113, 133) : tint);
            _qaVolumeText.Text = _vm.MasterMuted ? "Mudo" : $"{Math.Round(_vm.MasterVolume)}%";
        }

        if (_qaBatteryIcon != null && _qaBatteryText != null)
        {
            _qaBatteryIcon.Glyph = _vm.BatteryCharging ? "\uEBAB" : "\uE83F";
            _qaBatteryIcon.Foreground = new SolidColorBrush(_powerSaverActive
                ? Color.FromArgb(255, 251, 191, 36)
                : (_vm.BatteryPercent <= 20 && !_vm.BatteryCharging
                    ? Color.FromArgb(255, 251, 113, 133)
                    : Color.FromArgb(255, 74, 222, 128)));
            _qaBatteryText.Text = _vm.HasBattery ? $"{_vm.BatteryPercent}%" : (_powerSaverActive ? "Eco" : "AC");
        }

        if (_qaMicIcon != null)
        {
            _qaMicIcon.Glyph = _vm.MicMuted ? "\uF781" : "\uE720";
            _qaMicIcon.Foreground = new SolidColorBrush(_vm.MicMuted ? Color.FromArgb(255, 251, 113, 133) : tint);
        }

        if (_qaDarkIcon != null)
        {
            _qaDarkIcon.Glyph = _vm.DarkModeEnabled ? "\uE793" : "\uE706";
            _qaDarkIcon.Foreground = new SolidColorBrush(tint);
        }

        if (_qaWifiIcon != null)
            _qaWifiIcon.Foreground = new SolidColorBrush(_vm.WifiEnabled ? tint : Color.FromArgb(145, 251, 113, 133));

        if (_qaBluetoothIcon != null)
            _qaBluetoothIcon.Foreground = new SolidColorBrush(_vm.BluetoothEnabled ? tint : Color.FromArgb(145, 148, 163, 184));

        if (_qaAirplaneIcon != null)
            _qaAirplaneIcon.Foreground = new SolidColorBrush(_vm.AirplaneModeActive ? Color.FromArgb(255, 251, 191, 36) : tint);

        if (_qaCameraIcon != null)
            _qaCameraIcon.Foreground = new SolidColorBrush(_vm.CameraAllowed ? tint : Color.FromArgb(255, 251, 113, 133));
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
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
            });
        }
        catch { }
    }

    private void ShowPowerMenu(FrameworkElement anchor)
    {
        var menu = new MenuFlyout();

        var lockItem = new MenuFlyoutItem { Text = "Bloquear Computador", Icon = new FontIcon { Glyph = "\uE72E" } };
        lockItem.Click += (_, _) => _vm.LockWorkstation();
        menu.Items.Add(lockItem);

        var sleepItem = new MenuFlyoutItem { Text = "Suspender", Icon = new FontIcon { Glyph = "\uE708" } };
        sleepItem.Click += (_, _) => _systemControl.LaunchTarget("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0");
        menu.Items.Add(sleepItem);

        menu.Items.Add(new MenuFlyoutSeparator());

        var restartItem = new MenuFlyoutItem { Text = "Reiniciar Windows", Icon = new FontIcon { Glyph = "\uE777" } };
        restartItem.Click += (_, _) => _systemControl.LaunchTarget("shutdown.exe", "/r /t 0");
        menu.Items.Add(restartItem);

        var shutdownItem = new MenuFlyoutItem { Text = "Desligar Windows", Icon = new FontIcon { Glyph = "\uE7E8" } };
        shutdownItem.Click += (_, _) => _systemControl.LaunchTarget("shutdown.exe", "/s /t 0");
        menu.Items.Add(shutdownItem);

        menu.ShowAt(anchor);
    }

    #endregion

    #region Dock Estilo macOS, Gaveta de Apps & Rolagem

    private void RebuildDockIcons()
    {
        SetActiveDockIcon(null);
        DockPanelHost.Children.Clear();
        _dockIcons.Clear();

        var cfg = _settings.Current;
        Color tint = ResolveIconTint(cfg);

        if (!cfg.CollapseAppsToDrawer)
        {
            foreach (var app in _vm.PinnedApps)
            {
                if (!app.ShowOnBar) continue;

                var iconSrc = _iconService.GetIcon(app.TargetPath, app.UseRealIcon);
                var accent = _themeService.ParseColor(app.AccentHex, Color.FromArgb(255, 56, 189, 248));
                var ctrl = new DockIconControl(
                    app,
                    iconSrc,
                    cfg.BaseIconSize,
                    accent,
                    cfg.IconContainerStyle,
                    cfg.IconVisualType,
                    tint,
                    cfg.IconCornerRadius,
                    cfg.IconBorderThickness,
                    cfg.IconBackgroundOpacity);

                ctrl.LaunchRequested += item =>
                {
                    SetActiveDockIcon(ctrl);
                    if (_settings.Current.EnableLaunchBounce)
                        ctrl.TriggerBounce();
                    _vm.LaunchApp(item);
                };
                ctrl.RemoveRequested += item => _vm.RemovePinnedApp(item);
                ctrl.HideToDrawerRequested += item => SetAppShowOnBar(item, showOnBar: false);
                ctrl.AddRequested += OpenInstalledAppsPicker;
                ctrl.HoverEntered += icon =>
                {
                    if (_activeDockIcon == null)
                        SetActiveDockIcon(icon);
                };
                ctrl.HoverExited += icon =>
                {
                    if (ReferenceEquals(_activeDockIcon, icon))
                        SetActiveDockIcon(null);
                };

                _dockIcons.Add(ctrl);
                DockPanelHost.Children.Add(ctrl);
            }
        }

        RebuildInlineLeftTrayApps();
        UpdateDockPhysicsLoopState();
        DispatcherQueue.TryEnqueue(UpdateDockOverflowLayout);
    }

    private void UpdateDockPhysicsLoopState()
    {
        bool needPhysics = _dockIcons.Count > 0 && _settings.Current.EnableDockMagnification;
        if (needPhysics && !_dockPhysicsHooked)
        {
            CompositionTarget.Rendering += OnDockPhysicsFrame;
            _dockPhysicsHooked = true;
        }
        else if (!needPhysics && _dockPhysicsHooked)
        {
            CompositionTarget.Rendering -= OnDockPhysicsFrame;
            _dockPhysicsHooked = false;
        }
    }

    private void SetAppShowOnBar(PinnedApp app, bool showOnBar)
    {
        _settings.Update(cfg =>
        {
            var match = cfg.PinnedApps.FirstOrDefault(a => a.Id == app.Id);
            if (match != null)
                match.ShowOnBar = showOnBar;
            if (showOnBar && cfg.CollapseAppsToDrawer)
                cfg.CollapseAppsToDrawer = false;
        });
    }

    private void BarScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool vertical = _settings.Current.Position is DockEdge.Left or DockEdge.Right;
        if (!vertical)
        {
            ContentLayoutGrid.MinWidth = Math.Max(0, e.NewSize.Width - 24);
            ContentLayoutGrid.MinHeight = 0;
        }
        else
        {
            ContentLayoutGrid.MinHeight = Math.Max(0, e.NewSize.Height - 20);
            ContentLayoutGrid.MinWidth = 0;
        }
        UpdateDockOverflowLayout();
    }

    private void ContentLayoutGrid_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateDockOverflowLayout();

    private void UpdateDockOverflowLayout()
    {
        var cfg = _settings.Current;
        if (cfg.MarqueeOnlyMode || !cfg.ShowDock || cfg.CollapseAppsToDrawer || _dockIcons.Count == 0)
        {
            DockScrollLeftBtn.Visibility = Visibility.Collapsed;
            DockScrollRightBtn.Visibility = Visibility.Collapsed;
            DockOverflowBtn.Visibility = Visibility.Collapsed;
            return;
        }

        bool vertical = cfg.Position is DockEdge.Left or DockEdge.Right;
        double iconStride = Math.Clamp(cfg.BaseIconSize, 22, 48) + Math.Clamp(cfg.IconSpacing, 2, 22) + 10.0;
        double totalIconsExtent = _dockIcons.Count * iconStride + 12.0;
        int maxVisibleApps = Math.Clamp(cfg.MaxVisibleDockApps, 3, 24);
        double maxByCountExtent = maxVisibleApps * iconStride + 8.0;
        bool exceedsCountCap = _dockIcons.Count > maxVisibleApps;

        if (!vertical)
        {
            double barWidth = GlassSurface.ActualWidth - 24.0;
            if (barWidth <= 100) return;

            double nonDockW = 0;
            foreach (var (id, _) in AppSettings.AllBarModulesCatalog)
            {
                if (id is "dock" or "marquee") continue;
                var el = ResolveModuleElement(id);
                if (el != null && el.Visibility == Visibility.Visible)
                    nonDockW += Math.Max(0, el.ActualWidth) + cfg.BarSectionSpacing;
            }
            bool inlineMarquee = cfg.ShowMarquee && cfg.MarqueePlacement is not (MarqueePlacement.TopBand or MarqueePlacement.BottomBand);
            double marqueeReserve = inlineMarquee ? 140.0 : 12.0;
            double available = barWidth - nonDockW - 36.0 - marqueeReserve;

            bool needsOverflow = exceedsCountCap || totalIconsExtent > Math.Max(120.0, available);
            if (needsOverflow)
            {
                double arrowReserve = 22 + 22 + 26 + 16;
                double spaceBound = Math.Max(100.0, available - arrowReserve);
                double maxDockW = exceedsCountCap ? Math.Min(spaceBound, maxByCountExtent) : spaceBound;
                DockScrollViewer.MaxWidth = Math.Max(100.0, maxDockW);
                DockScrollLeftBtn.Visibility = Visibility.Visible;
                DockScrollRightBtn.Visibility = Visibility.Visible;
                DockOverflowBtn.Visibility = Visibility.Visible;
                ToolTipService.SetToolTip(DockOverflowBtn, $"Mostrar todos os {_vm.PinnedApps.Count} aplicativos");
            }
            else
            {
                DockScrollViewer.MaxWidth = double.PositiveInfinity;
                DockScrollLeftBtn.Visibility = Visibility.Collapsed;
                DockScrollRightBtn.Visibility = Visibility.Collapsed;
                DockOverflowBtn.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            double barHeight = GlassSurface.ActualHeight - 20.0;
            if (barHeight <= 100) return;

            double available = barHeight * 0.45;
            bool needsOverflow = exceedsCountCap || totalIconsExtent > Math.Max(100.0, available);
            if (needsOverflow)
            {
                double arrowReserve = 86.0;
                double spaceBound = Math.Max(90.0, available - arrowReserve);
                double maxDockH = exceedsCountCap ? Math.Min(spaceBound, maxByCountExtent) : spaceBound;
                DockScrollViewer.MaxHeight = Math.Max(90.0, maxDockH);
                DockScrollLeftBtn.Visibility = Visibility.Visible;
                DockScrollRightBtn.Visibility = Visibility.Visible;
                DockOverflowBtn.Visibility = Visibility.Visible;
            }
            else
            {
                DockScrollViewer.MaxHeight = double.PositiveInfinity;
                DockScrollLeftBtn.Visibility = Visibility.Collapsed;
                DockScrollRightBtn.Visibility = Visibility.Collapsed;
                DockOverflowBtn.Visibility = Visibility.Collapsed;
            }
        }

        UpdateDockScrollArrowStates();
    }

    private void UpdateDockScrollArrowStates()
    {
        if (DockScrollLeftBtn.Visibility != Visibility.Visible) return;

        bool vertical = _settings.Current.Position is DockEdge.Left or DockEdge.Right;
        double offset = vertical ? DockScrollViewer.VerticalOffset : DockScrollViewer.HorizontalOffset;
        double maxOffset = vertical ? DockScrollViewer.ScrollableHeight : DockScrollViewer.ScrollableWidth;

        DockScrollLeftBtn.Opacity = offset > 1.0 ? 1.0 : 0.4;
        DockScrollRightBtn.Opacity = offset < maxOffset - 1.0 ? 1.0 : 0.4;
    }

    private void DockScrollLeftBtn_Click(object sender, RoutedEventArgs e)
    {
        bool vertical = _settings.Current.Position is DockEdge.Left or DockEdge.Right;
        if (vertical)
            DockScrollViewer.ChangeView(null, Math.Max(0, DockScrollViewer.VerticalOffset - 140), null);
        else
            DockScrollViewer.ChangeView(Math.Max(0, DockScrollViewer.HorizontalOffset - 140), null, null);
    }

    private void DockScrollRightBtn_Click(object sender, RoutedEventArgs e)
    {
        bool vertical = _settings.Current.Position is DockEdge.Left or DockEdge.Right;
        if (vertical)
            DockScrollViewer.ChangeView(null, Math.Min(DockScrollViewer.ScrollableHeight, DockScrollViewer.VerticalOffset + 140), null);
        else
            DockScrollViewer.ChangeView(Math.Min(DockScrollViewer.ScrollableWidth, DockScrollViewer.HorizontalOffset + 140), null, null);
    }

    private void DockScrollViewer_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int delta = e.GetCurrentPoint(DockScrollViewer).Properties.MouseWheelDelta;
        if (delta == 0) return;

        bool vertical = _settings.Current.Position is DockEdge.Left or DockEdge.Right;
        double step = -Math.Sign(delta) * 90.0;

        if (vertical && DockScrollViewer.ScrollableHeight > 1)
        {
            DockScrollViewer.ChangeView(null, Math.Clamp(DockScrollViewer.VerticalOffset + step, 0, DockScrollViewer.ScrollableHeight), null);
            e.Handled = true;
        }
        else if (!vertical && DockScrollViewer.ScrollableWidth > 1)
        {
            DockScrollViewer.ChangeView(Math.Clamp(DockScrollViewer.HorizontalOffset + step, 0, DockScrollViewer.ScrollableWidth), null, null);
            e.Handled = true;
        }
    }

    private void BarScrollViewer_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (e.Handled) return;
        int delta = e.GetCurrentPoint(BarScrollViewer).Properties.MouseWheelDelta;
        if (delta == 0) return;

        bool vertical = _settings.Current.Position is DockEdge.Left or DockEdge.Right;
        double step = -Math.Sign(delta) * 100.0;

        if (!vertical && BarScrollViewer.ScrollableWidth > 1)
        {
            BarScrollViewer.ChangeView(Math.Clamp(BarScrollViewer.HorizontalOffset + step, 0, BarScrollViewer.ScrollableWidth), null, null);
            e.Handled = true;
        }
        else if (vertical && BarScrollViewer.ScrollableHeight > 1)
        {
            BarScrollViewer.ChangeView(null, Math.Clamp(BarScrollViewer.VerticalOffset + step, 0, BarScrollViewer.ScrollableHeight), null);
            e.Handled = true;
        }
    }

    private void DockScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
    {
        SetActiveDockIcon(null);
        UpdateDockScrollArrowStates();
    }

    private void AppDrawerBtn_Click(object sender, RoutedEventArgs e) => ToggleAppDrawerWindow();
    private void DockOverflowBtn_Click(object sender, RoutedEventArgs e) => ToggleAppDrawerWindow();

    private void ShowAppDrawerFlyout(FrameworkElement anchor) => ToggleAppDrawerWindow();

    private void ToggleAppDrawerWindow()
    {
        if (_appDrawerWindow is { IsPopupVisible: true })
        {
            _appDrawerWindow.HidePopup();
            return;
        }

        HideAllPooledPopups(except: _appDrawerWindow);
        if (_appDrawerWindow == null)
        {
            _appDrawerWindow = _services.GetRequiredService<AppDrawerWindow>();
            _appDrawerWindow.Closed += (_, _) => _appDrawerWindow = null;
            _appDrawerWindow.ManageAppsRequested += () => DispatcherQueue.TryEnqueue(OpenInstalledAppsPicker);
        }

        _windowManager.PositionPopupNearMainBar(_appDrawerWindow, 480, 520);
        _appDrawerWindow.ShowPopup();
    }

    private void SetActiveDockIcon(DockIconControl? icon)
    {
        if (ReferenceEquals(_activeDockIcon, icon)) return;

        if (_activeDockIcon != null)
        {
            _activeDockIcon.SetHoverVisual(false);
            Canvas.SetZIndex(_activeDockIcon, 0);
        }

        _activeDockIcon = icon;

        if (_activeDockIcon != null)
        {
            _activeDockIcon.SetHoverVisual(true);
            Canvas.SetZIndex(_activeDockIcon, 10);
        }
    }

    private DockIconControl? FindDockIconAtPoint(Windows.Foundation.Point ptInDock)
    {
        for (int i = 0; i < _dockIcons.Count; i++)
        {
            var icon = _dockIcons[i];
            if (icon.ActualWidth <= 0 || icon.ActualHeight <= 0) continue;

            var topLeft = icon.TransformToVisual(DockPanelHost)
                .TransformPoint(new Windows.Foundation.Point(0, 0));

            if (ptInDock.X >= topLeft.X && ptInDock.X <= topLeft.X + icon.ActualWidth &&
                ptInDock.Y >= topLeft.Y && ptInDock.Y <= topLeft.Y + icon.ActualHeight)
            {
                return icon;
            }
        }
        return null;
    }

    private void DockPanelHost_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(DockPanelHost).Position;
        SetActiveDockIcon(FindDockIconAtPoint(pt));
    }

    private void DockPanelHost_PointerExited(object sender, PointerRoutedEventArgs e) => SetActiveDockIcon(null);

    private void OnDockPhysicsFrame(object? sender, object e)
    {
        if (_dockIcons.Count == 0) return;

        var cfg = _settings.Current;
        bool liftUp = cfg.Position == DockEdge.Bottom;
        double maxScale = cfg.EnableDockMagnification ? Math.Clamp(cfg.MaxMagnificationScale, 1.0, 1.85) : 1.0;

        for (int i = 0; i < _dockIcons.Count; i++)
        {
            var icon = _dockIcons[i];
            bool isSelected = ReferenceEquals(icon, _activeDockIcon);
            double targetScale = (isSelected && cfg.EnableDockMagnification) ? maxScale : 1.0;

            icon.SetTargetScale(targetScale);
            icon.StepPhysics(cfg.SpringStiffness, cfg.SpringDamping, liftUp);
        }
    }

    private void RootGrid_DragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Fixar na RRZC BAR";
            e.DragUIOverride.IsCaptionVisible = true;
        }
    }

    private async void RootGrid_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item.Path))
                    _vm.PinFilePath(item.Path);
            }
        }
        catch { }
    }

    #endregion

    #region Arraste Livre Multi-Monitor & Auto-Hide

    private void DragHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_settings.Current.IsPositionLocked) return;
        if (!e.GetCurrentPoint(DragHandle).Properties.IsLeftButtonPressed) return;

        _isDraggingBar = true;
        DragHandle.CapturePointer(e.Pointer);
        _windowManager.BeginManualDrag(this, null, null);
        e.Handled = true;
    }

    private void GlassSurface_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_settings.Current.IsPositionLocked) return;
        if (!e.GetCurrentPoint(GlassSurface).Properties.IsLeftButtonPressed) return;

        var altState = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Menu);
        if (!altState.HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;

        _isDraggingBar = true;
        GlassSurface.CapturePointer(e.Pointer);
        _windowManager.BeginManualDrag(this, null, null);
        e.Handled = true;
    }

    private void DragHandle_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDraggingBar) return;
        _windowManager.ContinueManualDrag(this, null);
        e.Handled = true;
    }

    private void DragHandle_PointerReleased(object sender, PointerRoutedEventArgs e) => CompleteDrag(e.Pointer);
    private void DragHandle_PointerCaptureLost(object sender, PointerRoutedEventArgs e) => CompleteDrag(null);

    private void CompleteDrag(Pointer? pointer)
    {
        if (!_isDraggingBar) return;
        _isDraggingBar = false;
        if (pointer != null)
        {
            DragHandle.ReleasePointerCapture(pointer);
            GlassSurface.ReleasePointerCapture(pointer);
        }

        _windowManager.EndManualDrag((x, y) =>
        {
            _settings.Update(cfg =>
            {
                cfg.Position = DockEdge.Floating;
                cfg.FloatingX = x;
                cfg.FloatingY = y;
            }, notify: false);
        });
    }

    private void CheckMaximizedAppAutoHide()
    {
        var cfg = _settings.Current;
        if (_isMinimizedToMascot || _isDraggingBar) return;

        if (!cfg.HideWhenAppMaximized)
        {
            if (_isHiddenByMaximized)
            {
                _isHiddenByMaximized = false;
                _windowManager.SetBarMaximizedHidden(false, cfg);
            }
            return;
        }

        // Mantém visível se algum popup da RRZC BAR estiver aberto ou o mouse estiver sobre a barra
        if (HasOpenPopup() || _isPointerInsideBar)
        {
            if (_isHiddenByMaximized)
            {
                _isHiddenByMaximized = false;
                _windowManager.SetBarMaximizedHidden(false, cfg);
            }
            return;
        }

        // Se estiver oculta por app maximizado e o usuário encostar o mouse na borda, revela temporariamente
        if (_isHiddenByMaximized && cfg.RevealOnEdgeWhenMaximized && _windowManager.IsCursorAtBarEdge(cfg))
        {
            _isHiddenByMaximized = false;
            _windowManager.SetBarMaximizedHidden(false, cfg);
            return;
        }

        bool appMaximized = _windowManager.IsForegroundAppMaximizedOnBarMonitor(cfg);
        if (appMaximized && !_isHiddenByMaximized)
        {
            _isHiddenByMaximized = true;
            _windowManager.SetBarMaximizedHidden(true, cfg);
        }
        else if (!appMaximized && _isHiddenByMaximized)
        {
            _isHiddenByMaximized = false;
            _windowManager.SetBarMaximizedHidden(false, cfg);
        }
    }

    private void RootGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _isPointerInsideBar = true;
        NeonBorder.IsHovered = true;
        _autoHideTimer.Stop();
        if (_isAutoHidden)
        {
            _isAutoHidden = false;
            _windowManager.SetAutoHidden(false, _settings.Current);
        }
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(RootGrid).Position;
        NeonBorder.SetPointerPosition(pt.X, pt.Y, true);
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        _isPointerInsideBar = false;
        NeonBorder.IsHovered = false;
        NeonBorder.SetPointerPosition(-1, -1, false);
        if (_settings.Current.AutoHide && !_isDraggingBar && !HasOpenPopup())
            _autoHideTimer.Start();
    }

    #endregion

    #region Menu de Contexto & Botões da Barra

    private void RootGrid_RightTapped(object sender, RightTappedRoutedEventArgs e) => ShowQuickContextMenu(RootGrid, e.GetPosition(RootGrid));
    private void BrandButton_Click(object sender, RoutedEventArgs e) => ShowQuickContextMenu(BrandButton, new Windows.Foundation.Point(0, BrandButton.ActualHeight + 4));

    private void ShowQuickContextMenu(FrameworkElement anchor, Windows.Foundation.Point pos)
    {
        var menu = new MenuFlyout();

        var openDrawerTopItem = new MenuFlyoutItem
        {
            Text = "Gaveta de Aplicativos (⊞)",
            Icon = new FontIcon { Glyph = "\uE71D" }
        };
        openDrawerTopItem.Click += (_, _) => ShowAppDrawerFlyout(AppDrawerBtn.Visibility == Visibility.Visible ? AppDrawerBtn : RootGrid);
        menu.Items.Add(openDrawerTopItem);

        var timerTopItem = new MenuFlyoutItem
        {
            Text = "Timer / Cronômetro / Pomodoro",
            Icon = new FontIcon { Glyph = "\uE916" }
        };
        timerTopItem.Click += (_, _) => ToggleTimerWindow();
        menu.Items.Add(timerTopItem);

        var clipboardTopItem = new MenuFlyoutItem
        {
            Text = "Área de Transferência (Histórico)",
            Icon = new FontIcon { Glyph = "\uE77F" }
        };
        clipboardTopItem.Click += (_, _) => ToggleClipboardWindow();
        menu.Items.Add(clipboardTopItem);

        var voiceSub = new MenuFlyoutSubItem { Text = "Voz Natural, Ecrã & Comandos", Icon = new FontIcon { Glyph = "\uE720" } };
        var voiceTalkItem = new MenuFlyoutItem { Text = "🎙️ Comandos de Voz & Falar com IA (Ctrl+Alt+F)", Icon = new FontIcon { Glyph = "\uE720" } };
        voiceTalkItem.Click += (_, _) => OpenVoiceAssistantWindow(autoListen: true);
        voiceSub.Items.Add(voiceTalkItem);

        var readFullItem = new MenuFlyoutItem { Text = "🔊 Ler Ecrã Inteiro com Voz Natural (Ctrl+Alt+L)", Icon = new FontIcon { Glyph = "\uE767" } };
        readFullItem.Click += (_, _) => _ = ReadFullScreenWithVoiceAsync();
        voiceSub.Items.Add(readFullItem);

        var selReadItem = new MenuFlyoutItem { Text = "✂️ Selecionar no Ecrã para Ler", Icon = new FontIcon { Glyph = "\uE8C4" } };
        selReadItem.Click += (_, _) => StartScreenSelection(ScreenSelectionAction.Read);
        voiceSub.Items.Add(selReadItem);

        var selSearchItem = new MenuFlyoutItem { Text = "🔍 Selecionar no Ecrã para Pesquisar", Icon = new FontIcon { Glyph = "\uE721" } };
        selSearchItem.Click += (_, _) => StartScreenSelection(ScreenSelectionAction.Search);
        voiceSub.Items.Add(selSearchItem);

        var selGuessItem = new MenuFlyoutItem { Text = "✨ Selecionar no Ecrã para Adivinhar (IA)", Icon = new FontIcon { Glyph = "\uE99A" } };
        selGuessItem.Click += (_, _) => StartScreenSelection(ScreenSelectionAction.Guess);
        voiceSub.Items.Add(selGuessItem);

        var stopSpeechItem = new MenuFlyoutItem { Text = "⏹ Parar Leitura de Voz", Icon = new FontIcon { Glyph = "\uE71A" } };
        stopSpeechItem.Click += (_, _) => _naturalVoice.Stop();
        voiceSub.Items.Add(stopSpeechItem);
        menu.Items.Add(voiceSub);

        var hotkeysCfgItem = new MenuFlyoutItem
        {
            Text = "Teclas de Atalho Globais...",
            Icon = new FontIcon { Glyph = "\uE765" }
        };
        hotkeysCfgItem.Click += (_, _) => OpenSettingsWindow("Hotkeys");
        menu.Items.Add(hotkeysCfgItem);

        var mediaCfgItem = new MenuFlyoutItem
        {
            Text = "Mídia & Player Global...",
            Icon = new FontIcon { Glyph = "\uE8D6" }
        };
        mediaCfgItem.Click += (_, _) => OpenSettingsWindow("Media");
        menu.Items.Add(mediaCfgItem);

        var layoutIconsItem = new MenuFlyoutItem
        {
            Text = "Reorganizar Barra, Ícones & Ações Rápidas...",
            Icon = new FontIcon { Glyph = "\uE8A9" }
        };
        layoutIconsItem.Click += (_, _) => OpenSettingsWindow("LayoutIcons");
        menu.Items.Add(layoutIconsItem);

        var ccCfgItem = new MenuFlyoutItem
        {
            Text = "Configurar Central de Ações...",
            Icon = new FontIcon { Glyph = "\uE9E9" }
        };
        ccCfgItem.Click += (_, _) => OpenSettingsWindow("ControlCenter");
        menu.Items.Add(ccCfgItem);

        var animCfgItem = new MenuFlyoutItem
        {
            Text = "Animações, Bordas & Efeitos do Menu...",
            Icon = new FontIcon { Glyph = "\uE945" }
        };
        animCfgItem.Click += (_, _) => OpenSettingsWindow("Animations");
        menu.Items.Add(animCfgItem);

        var appsSub = new MenuFlyoutSubItem { Text = "Aplicativos & Gaveta", Icon = new FontIcon { Glyph = "\uE71D" } };

        var openDrawerItem = new MenuFlyoutItem { Text = "Abrir Gaveta de Aplicativos", Icon = new FontIcon { Glyph = "\uE71D" } };
        openDrawerItem.Click += (_, _) => ShowAppDrawerFlyout(AppDrawerBtn.Visibility == Visibility.Visible ? AppDrawerBtn : RootGrid);
        appsSub.Items.Add(openDrawerItem);

        var collapseDrawerToggle = new ToggleMenuFlyoutItem
        {
            Text = "Ocultar apps na barra (só gaveta)",
            IsChecked = _settings.Current.CollapseAppsToDrawer
        };
        collapseDrawerToggle.Click += (_, _) => _settings.Update(c => c.CollapseAppsToDrawer = !c.CollapseAppsToDrawer);
        appsSub.Items.Add(collapseDrawerToggle);

        var pickInstalledItem = new MenuFlyoutItem { Text = "Selecionar apps instalados...", Icon = new FontIcon { Glyph = "\uE710" } };
        pickInstalledItem.Click += (_, _) => OpenInstalledAppsPicker();
        appsSub.Items.Add(pickInstalledItem);

        var addFromFileItem = new MenuFlyoutItem { Text = "Adicionar arquivo (.exe / .lnk)...", Icon = new FontIcon { Glyph = "\uE8E5" } };
        addFromFileItem.Click += (_, _) => _ = PickAndPinAppAsync();
        appsSub.Items.Add(addFromFileItem);

        var removeSub = new MenuFlyoutSubItem { Text = "Remover aplicativo", Icon = new FontIcon { Glyph = "\uE74D" } };
        if (_vm.PinnedApps.Count == 0)
        {
            removeSub.Items.Add(new MenuFlyoutItem { Text = "(Nenhum aplicativo)", IsEnabled = false });
        }
        else
        {
            foreach (var app in _vm.PinnedApps)
            {
                var captured = app;
                var rmItem = new MenuFlyoutItem { Text = captured.Name, Icon = new FontIcon { Glyph = "\uE711" } };
                rmItem.Click += (_, _) => _vm.RemovePinnedApp(captured);
                removeSub.Items.Add(rmItem);
            }
        }
        appsSub.Items.Add(removeSub);
        menu.Items.Add(appsSub);

        var minimizeItem = new MenuFlyoutItem { Text = "Minimizar para Robô Vivo", Icon = new FontIcon { Glyph = "\uE921" } };
        minimizeItem.Click += (_, _) => MinimizeToMascot();
        menu.Items.Add(minimizeItem);

        var robotSettingsItem = new MenuFlyoutItem { Text = "Configurar Robô Minimizado...", Icon = new FontIcon { Glyph = "\uE99A" } };
        robotSettingsItem.Click += (_, _) => OpenSettingsWindow("Mascot");
        menu.Items.Add(robotSettingsItem);

        var marqueeSub = new MenuFlyoutSubItem { Text = "Letreiro (Marquee)", Icon = new FontIcon { Glyph = "\uE8BD" } };
        var marqueeShowToggle = new ToggleMenuFlyoutItem { Text = "Exibir Letreiro", IsChecked = _settings.Current.ShowMarquee };
        marqueeShowToggle.Click += (_, _) => _settings.Update(c => c.ShowMarquee = !c.ShowMarquee);
        marqueeSub.Items.Add(marqueeShowToggle);

        var marqueeOnlyToggle = new ToggleMenuFlyoutItem { Text = "Modo Apenas Letreiro", IsChecked = _settings.Current.MarqueeOnlyMode };
        marqueeOnlyToggle.Click += (_, _) => _settings.Update(c =>
        {
            c.MarqueeOnlyMode = !c.MarqueeOnlyMode;
            if (c.MarqueeOnlyMode) c.ShowMarquee = true;
        });
        marqueeSub.Items.Add(marqueeOnlyToggle);

        var marqueePosSub = new MenuFlyoutSubItem { Text = "Posição do Letreiro" };
        foreach (var (mLabel, mPos) in new[]
        {
            ("Centro da Barra", MarqueePlacement.Center),
            ("Esquerda", MarqueePlacement.Left),
            ("Direita", MarqueePlacement.Right),
            ("Faixa Superior", MarqueePlacement.TopBand),
            ("Faixa Inferior", MarqueePlacement.BottomBand)
        })
        {
            var mi = new ToggleMenuFlyoutItem { Text = mLabel, IsChecked = _settings.Current.MarqueePlacement == mPos };
            mi.Click += (_, _) => _settings.Update(c => { c.MarqueePlacement = mPos; c.ShowMarquee = true; });
            marqueePosSub.Items.Add(mi);
        }
        marqueeSub.Items.Add(marqueePosSub);
        menu.Items.Add(marqueeSub);

        menu.Items.Add(new MenuFlyoutSeparator());

        var lockToggle = new ToggleMenuFlyoutItem
        {
            Text = _settings.Current.IsPositionLocked ? "Destravar posição" : "Travar posição",
            IsChecked = _settings.Current.IsPositionLocked
        };
        lockToggle.Click += (_, _) => _vm.TogglePositionLock();
        menu.Items.Add(lockToggle);

        var posSub = new MenuFlyoutSubItem { Text = "Posição da Barra" };
        foreach (var (label, edge) in new[] { ("Topo", "Top"), ("Base", "Bottom"), ("Esquerda", "Left"), ("Direita", "Right"), ("Flutuante Livre", "Floating") })
        {
            var mi = new MenuFlyoutItem { Text = label };
            mi.Click += (_, _) => _vm.SetDockEdge(edge);
            posSub.Items.Add(mi);
        }
        menu.Items.Add(posSub);

        var themeSub = new MenuFlyoutSubItem { Text = "Galeria de Temas" };
        foreach (var preset in ThemeProfile.Presets)
        {
            var mi = new MenuFlyoutItem { Text = preset.Name };
            mi.Click += (_, _) =>
            {
                _settings.Update(cfg =>
                {
                    cfg.ThemeId = preset.Id;
                    cfg.Backdrop = preset.RecommendedBackdrop;
                    cfg.BorderPrimaryHex = preset.BorderPrimaryHex;
                    cfg.BorderSecondaryHex = preset.BorderSecondaryHex;
                    cfg.BorderTertiaryHex = preset.BorderTertiaryHex;
                    cfg.NeonMode = preset.DefaultNeonMode;
                    cfg.CornerRadius = preset.RecommendedCornerRadius;
                });
                _themeService.Apply(_settings.Current);
            };
            themeSub.Items.Add(mi);
        }
        menu.Items.Add(themeSub);

        var alwaysOnTopToggle = new ToggleMenuFlyoutItem
        {
            Text = "Sobrepor outros aplicativos (Sempre no topo)",
            IsChecked = _settings.Current.AlwaysOnTop
        };
        alwaysOnTopToggle.Click += (_, _) => _settings.Update(c => c.AlwaysOnTop = !c.AlwaysOnTop);
        menu.Items.Add(alwaysOnTopToggle);

        var hideOnMaxToggle = new ToggleMenuFlyoutItem
        {
            Text = "Ocultar automaticamente com app maximizado",
            IsChecked = _settings.Current.HideWhenAppMaximized
        };
        hideOnMaxToggle.Click += (_, _) => _settings.Update(c => c.HideWhenAppMaximized = !c.HideWhenAppMaximized);
        menu.Items.Add(hideOnMaxToggle);

        var autoHideItem = new ToggleMenuFlyoutItem { Text = "Auto-Hide Inteligente", IsChecked = _settings.Current.AutoHide };
        autoHideItem.Click += (_, _) => _vm.ToggleAutoHide();
        menu.Items.Add(autoHideItem);

        menu.Items.Add(new MenuFlyoutSeparator());

        var settingsItem = new MenuFlyoutItem { Text = "Configurações & Bordas Neon...", Icon = new FontIcon { Glyph = "\uE713" } };
        settingsItem.Click += (_, _) => OpenSettingsWindow();
        menu.Items.Add(settingsItem);

        var aboutItem = new MenuFlyoutItem { Text = "Sobre o Desenvolvedor (Rafael Rodrigo)...", Icon = new FontIcon { Glyph = "\uE946" } };
        aboutItem.Click += (_, _) => OpenSettingsWindow("About");
        menu.Items.Add(aboutItem);

        var exitItem = new MenuFlyoutItem { Text = "Encerrar RRZC BAR", Icon = new FontIcon { Glyph = "\uE7E8" } };
        exitItem.Click += (_, _) => Close();
        menu.Items.Add(exitItem);

        menu.ShowAt(anchor, pos);
    }

    private void AddAppButton_Click(object sender, RoutedEventArgs e) => OpenInstalledAppsPicker();

    private async Task PickAndPinAppAsync()
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".exe");
            picker.FileTypeFilter.Add(".lnk");
            picker.FileTypeFilter.Add(".bat");
            picker.FileTypeFilter.Add(".cmd");
            picker.FileTypeFilter.Add(".url");
            InitializeWithWindow.Initialize(picker, _windowManager.MainHwnd);

            StorageFile? file = await picker.PickSingleFileAsync();
            if (file != null)
                _vm.PinFilePath(file.Path);
        }
        catch { }
    }

    private void SearchPillBtn_Click(object sender, RoutedEventArgs e) => ToggleSearchWindow();
    private void AiPillBtn_Click(object sender, RoutedEventArgs e) => OpenAiWindow(null);
    private void LockPositionBtn_Click(object sender, RoutedEventArgs e) => _vm.TogglePositionLock();
    private void MinimizeBtn_Click(object sender, RoutedEventArgs e) => MinimizeToMascot();
    private void SettingsBtn_Click(object sender, RoutedEventArgs e) => OpenSettingsWindow();

    #endregion

    #region Minimizar para Robô Vivo & Gerenciamento dos Flyouts

    private bool HasOpenPopup()
        => (_controlCenterWindow?.IsPopupVisible ?? false)
        || (_timerWindow?.IsPopupVisible ?? false)
        || (_clipboardWindow?.IsPopupVisible ?? false)
        || (_voiceWindow?.IsPopupVisible ?? false)
        || (_appDrawerWindow?.IsPopupVisible ?? false)
        || _searchWindow != null
        || _aiWindow != null
        || _settingsWindow != null
        || _installedAppsWindow != null;

    private void HideAllPooledPopups(object? except = null)
    {
        if (!ReferenceEquals(_controlCenterWindow, except) && _controlCenterWindow is { IsPopupVisible: true }) _controlCenterWindow.HidePopup();
        if (!ReferenceEquals(_timerWindow, except) && _timerWindow is { IsPopupVisible: true }) _timerWindow.HidePopup();
        if (!ReferenceEquals(_clipboardWindow, except) && _clipboardWindow is { IsPopupVisible: true }) _clipboardWindow.HidePopup();
        if (!ReferenceEquals(_voiceWindow, except) && _voiceWindow is { IsPopupVisible: true }) _voiceWindow.HidePopup();
        if (!ReferenceEquals(_appDrawerWindow, except) && _appDrawerWindow is { IsPopupVisible: true }) _appDrawerWindow.HidePopup();
    }

    private void MinimizeToMascot()
    {
        if (_isMinimizedToMascot) return;
        _isMinimizedToMascot = true;

        HideAllPooledPopups();
        _searchWindow?.Close();
        _aiWindow?.Close();
        _installedAppsWindow?.Close();

        _autoHideTimer.Stop();
        _windowManager.UnregisterAppBar();
        NativeMethods.ShowWindow(_windowManager.MainHwnd, NativeMethods.SW_HIDE);

        if (_mascotWindow == null)
        {
            _mascotWindow = _services.GetRequiredService<MascotBubbleWindow>();
            _mascotWindow.RestoreRequested += () => DispatcherQueue.TryEnqueue(RestoreFromMascot);
            _mascotWindow.OpenSettingsRequested += tab => DispatcherQueue.TryEnqueue(() => OpenSettingsWindow(tab));
            _mascotWindow.ExitRequested += () => DispatcherQueue.TryEnqueue(Close);
        }

        _mascotWindow.ShowBubble();
    }

    private void RestoreFromMascot()
    {
        if (!_isMinimizedToMascot) return;
        _isMinimizedToMascot = false;

        _mascotWindow?.HideBubble();
        NativeMethods.ShowWindow(_windowManager.MainHwnd, NativeMethods.SW_SHOW);
        _windowManager.ApplyBarLayout(_settings.Current);
        Activate();
    }

    private void OpenInstalledAppsPicker()
    {
        if (_installedAppsWindow != null)
        {
            _installedAppsWindow.Activate();
            return;
        }

        _installedAppsWindow = _services.GetRequiredService<InstalledAppsPickerWindow>();
        _installedAppsWindow.Closed += (_, _) => _installedAppsWindow = null;
        _windowManager.PositionPopupNearMainBar(_installedAppsWindow, 540, 560);
        _installedAppsWindow.Activate();
    }

    private void OpenSettingsWindow(string? initialTab = null)
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = _services.GetRequiredService<SettingsWindow>();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        if (!string.IsNullOrWhiteSpace(initialTab))
            _settingsWindow.SelectTab(initialTab);

        _settingsWindow.Activate();
    }

    private void ToggleTimerWindow()
    {
        if (_timerWindow is { IsPopupVisible: true })
        {
            _timerWindow.HidePopup();
            return;
        }

        HideAllPooledPopups(except: _timerWindow);
        if (_timerWindow == null)
        {
            _timerWindow = _services.GetRequiredService<TimerFlyoutWindow>();
            _timerWindow.Closed += (_, _) => _timerWindow = null;
            _timerWindow.ShowOnRobotRequested += () => DispatcherQueue.TryEnqueue(MinimizeToMascot);
        }

        _windowManager.PositionPopupNearMainBar(_timerWindow, 376, 404);
        _timerWindow.ShowPopup();
    }

    private void ToggleClipboardWindow()
    {
        if (_clipboardWindow is { IsPopupVisible: true })
        {
            _clipboardWindow.HidePopup();
            return;
        }

        HideAllPooledPopups(except: _clipboardWindow);
        if (_clipboardWindow == null)
        {
            _clipboardWindow = _services.GetRequiredService<ClipboardFlyoutWindow>();
            _clipboardWindow.Closed += (_, _) => _clipboardWindow = null;
            _clipboardWindow.AskAiRequested += text => DispatcherQueue.TryEnqueue(() => OpenAiWindow(text));
        }

        _windowManager.PositionPopupNearMainBar(_clipboardWindow, 470, 520);
        _clipboardWindow.ShowPopup();
    }

    private void ToggleControlCenterWindow()
    {
        if (_controlCenterWindow is { IsPopupVisible: true })
        {
            _controlCenterWindow.HidePopup();
            return;
        }

        HideAllPooledPopups(except: _controlCenterWindow);
        if (_controlCenterWindow == null)
        {
            _controlCenterWindow = _services.GetRequiredService<ControlCenterWindow>();
            _controlCenterWindow.Closed += (_, _) => _controlCenterWindow = null;
            _controlCenterWindow.OpenSettingsTabRequested += tab => DispatcherQueue.TryEnqueue(() => OpenSettingsWindow(tab));
            _controlCenterWindow.OpenSearchRequested += () => DispatcherQueue.TryEnqueue(ToggleSearchWindow);
            _controlCenterWindow.OpenAiRequested += () => DispatcherQueue.TryEnqueue(() => OpenAiWindow(null));
            _controlCenterWindow.OpenTimerRequested += () => DispatcherQueue.TryEnqueue(ToggleTimerWindow);
            _controlCenterWindow.OpenClipboardRequested += () => DispatcherQueue.TryEnqueue(ToggleClipboardWindow);
            _controlCenterWindow.OpenAppDrawerRequested += () => DispatcherQueue.TryEnqueue(ToggleAppDrawerWindow);
            _controlCenterWindow.OpenScreenSelectRequested += () => DispatcherQueue.TryEnqueue(() => StartScreenSelection(null));
            _controlCenterWindow.OpenVoiceAssistantRequested += () => DispatcherQueue.TryEnqueue(() => OpenVoiceAssistantWindow(autoListen: true));
        }

        int ccWidth = (int)Math.Clamp(_settings.Current.ControlCenterWidth, 380, 640);
        _windowManager.PositionPopupNearMainBar(_controlCenterWindow, ccWidth, 480);
        _controlCenterWindow.ShowPopup();
    }

    private void HandleUsbDeviceEvent(UsbDeviceEventInfo info)
    {
        var cfg = _settings.Current;
        if (!cfg.NotifyUsbDevices) return;

        _usbToastWindow ??= _services.GetRequiredService<UsbNotificationWindow>();
        _usbToastWindow.ShowNotification(info);

        if (cfg.NotifyUsbPlaySound)
        {
            var snd = info.IsConnected ? MascotSoundKind.Chirp : MascotSoundKind.Curious;
            _mascotSound.Play(snd, true, cfg.MascotSoundPack);
        }

        if (_isMinimizedToMascot)
            _mascotWindow?.NotifyUsbEvent(info.IsConnected);
    }

    private void OpenVoiceAssistantWindow(bool autoListen = false)
    {
        HideAllPooledPopups(except: _voiceWindow);
        if (_voiceWindow == null)
        {
            _voiceWindow = _services.GetRequiredService<VoiceAssistantWindow>();
            _voiceWindow.Closed += (_, _) => _voiceWindow = null;
            _voiceWindow.ReadFullScreenRequested += () => DispatcherQueue.TryEnqueue(() => _ = ReadFullScreenWithVoiceAsync());
            _voiceWindow.SelectScreenRequested += act => DispatcherQueue.TryEnqueue(() => StartScreenSelection(act));
        }

        _windowManager.PositionPopupNearMainBar(_voiceWindow, 560, 560);
        _voiceWindow.ShowPopup();
        if (autoListen)
            _ = _voiceWindow.StartListeningNowAsync();
    }

    private void StartScreenSelection(ScreenSelectionAction? presetAction)
    {
        var overlay = new ScreenSelectionOverlayWindow(presetAction);
        overlay.SelectionCompleted += outcome => DispatcherQueue.TryEnqueue(() => _ = HandleScreenSelectionOutcomeAsync(outcome));
        overlay.Activate();
    }

    private async Task ReadFullScreenWithVoiceAsync()
    {
        await Task.Delay(140);
        var cap = await _screenOcr.CaptureAndReadFullScreenAsync();
        if (cap == null || string.IsNullOrWhiteSpace(cap.ExtractedText))
        {
            OpenVoiceAssistantWindow(autoListen: false);
            _voiceWindow?.AppendExternalResult("🔊 Leitura de Ecrã", "Não foi encontrado texto legível na tela atual.", autoSpeak: true);
            return;
        }

        OpenVoiceAssistantWindow(autoListen: false);
        _voiceWindow?.AppendExternalResult("🔊 Leitura do Ecrã (Voz Natural)", cap.ExtractedText, autoSpeak: true);
    }

    private async Task HandleScreenSelectionOutcomeAsync(ScreenSelectionOutcome outcome)
    {
        // Aguarda o overlay desaparecer completamente antes de capturar os pixels limpos
        await Task.Delay(150);

        if (outcome.Action == ScreenSelectionAction.ReadFullScreen)
        {
            await ReadFullScreenWithVoiceAsync();
            return;
        }

        var cap = await _screenOcr.CaptureAndReadRegionAsync(outcome.PhysicalX, outcome.PhysicalY, outcome.PhysicalWidth, outcome.PhysicalHeight);
        if (cap == null) return;

        switch (outcome.Action)
        {
            case ScreenSelectionAction.Read:
                OpenVoiceAssistantWindow(autoListen: false);
                if (string.IsNullOrWhiteSpace(cap.ExtractedText))
                    _voiceWindow?.AppendExternalResult("🔊 Leitura da Seleção", "Nenhum texto reconhecido na área selecionada.", autoSpeak: true);
                else
                    _voiceWindow?.AppendExternalResult("🔊 Leitura da Seleção (Voz Natural)", cap.ExtractedText, autoSpeak: true);
                break;

            case ScreenSelectionAction.Copy:
                if (!string.IsNullOrWhiteSpace(cap.ExtractedText))
                {
                    var dp = new DataPackage();
                    dp.SetText(cap.ExtractedText);
                    Clipboard.SetContent(dp);
                    OpenVoiceAssistantWindow(autoListen: false);
                    _voiceWindow?.AppendExternalResult("📋 Texto Copiado (OCR)", cap.ExtractedText, autoSpeak: false);
                }
                break;

            case ScreenSelectionAction.Search:
                if (!string.IsNullOrWhiteSpace(cap.ExtractedText))
                {
                    string query = cap.ExtractedText.Replace("\r", " ").Replace("\n", " ").Trim();
                    if (query.Length > 180) query = query[..180];
                    LaunchWebSearch(query);
                }
                else
                {
                    OpenVoiceAssistantWindow(autoListen: false);
                    _voiceWindow?.AppendExternalResult("🔍 Pesquisar Seleção", "Nenhum texto encontrado na área selecionada para pesquisar.", autoSpeak: false);
                }
                break;

            case ScreenSelectionAction.Guess:
                OpenVoiceAssistantWindow(autoListen: false);
                _voiceWindow?.AppendExternalResult("✨ Adivinhar / Analisar Seleção", "Analisando o conteúdo capturado da tela com IA...", autoSpeak: false);
                string prompt = string.IsNullOrWhiteSpace(cap.ExtractedText)
                    ? "Observe atentamente esta imagem recortada da tela do usuário. Identifique, adivinhe o que é e explique de forma clara, direta e útil em português."
                    : $"Observe esta imagem recortada da tela do usuário (texto OCR detectado: \"{cap.ExtractedText}\"). Adivinhe, identifique, explique ou responda de forma clara, direta e útil em português.";

                AiResponse resp = cap.PngBytes.Length > 0
                    ? await _aiClient.SendVisionPromptAsync(cap.PngBytes, prompt)
                    : await _aiClient.SendChatAsync([new ChatMessageItem { IsUser = true, Content = prompt }]);

                string answer = resp.Success ? resp.Content : resp.ErrorMessage;
                _voiceWindow?.AppendExternalResult($"✨ Resultado IA ({resp.ModelUsed})", answer, autoSpeak: _settings.Current.VoiceAutoSpeakAiGuess);
                break;
        }
    }

    private void LaunchWebSearch(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        string tpl = string.IsNullOrWhiteSpace(_settings.Current.WebSearchUrlTemplate)
            ? "https://www.google.com/search?q={0}"
            : _settings.Current.WebSearchUrlTemplate;
        string url = string.Format(tpl, Uri.EscapeDataString(query));
        _systemControl.LaunchTarget(url);
    }

    private void ToggleSearchWindow()
    {
        if (_searchWindow != null)
        {
            _searchWindow.Close();
            _searchWindow = null;
            return;
        }

        OpenSearchWindow(SearchCategory.All);
    }

    private void OpenSearchWindow(SearchCategory category)
    {
        if (_searchWindow == null)
        {
            _searchWindow = _services.GetRequiredService<SearchFlyoutWindow>();
            _searchWindow.Closed += (_, _) => _searchWindow = null;
            _windowManager.PositionPopupNearMainBar(_searchWindow, 620, 520);
        }

        _searchWindow.SelectCategory(category);
        _searchWindow.Activate();
    }

    private void OpenAiWindow(string? initialPrompt)
    {
        if (_aiWindow == null)
        {
            _aiWindow = _services.GetRequiredService<AiFlyoutWindow>();
            _aiWindow.Closed += (_, _) => _aiWindow = null;
            _windowManager.PositionPopupNearMainBar(_aiWindow, 480, 560);
        }

        _aiWindow.Activate();
        if (!string.IsNullOrWhiteSpace(initialPrompt))
            _aiWindow.SendExternalPrompt(initialPrompt);
    }

    #endregion
}

using CommunityToolkit.Mvvm.ComponentModel;

namespace AuraBar.WinUI.Core.Models;

public enum DockEdge
{
    Top,
    Bottom,
    Left,
    Right,
    Floating
}

public enum BackdropKind
{
    LiquidGlass,
    DesktopAcrylic,
    Mica,
    MicaAlt
}

public enum BarBorderStyle
{
    Solid,
    Dashed,
    Dotted,
    DoubleGlow,
    TopBottomRim,
    BottomAccent,
    PillGlassRim,
    None
}

public enum IconContainerStyle
{
    CleanFloating,
    GlassSquare,
    OutlineOnly,
    PillSoft,
    NeonGlowFrame
}

public enum IconVisualType
{
    RealColor,
    MonochromeGlyph,
    DuotoneNeon
}

public enum IconColorTheme
{
    ThemeAccent,
    PureWhite,
    Lavender,
    NeonCyan,
    EmeraldMint,
    RosePink,
    GoldenAmber,
    CustomHex
}

public enum NeonAnimationMode
{
    None,
    StaticGlow,
    ChromaFlow,
    Breathing,
    AudioReactive,
    HoverReactive,
    CometOrbit,
    DualWave,
    MouseSpotlight
}

public enum ControlCenterTileStyle
{
    GlassCards,
    PillCompact,
    NeonOutline
}

public enum MenuOpenAnimation
{
    None,
    Fade,
    SlideEdge,
    SpringPop,
    LiquidExpand
}

public enum MenuHoverEffect
{
    None,
    SoftScale,
    NeonPulse,
    FloatLift,
    MagneticGlow
}

public enum MenuClickEffect
{
    None,
    Bounce,
    NeonFlash,
    MicroPress
}

public enum InlineTrayAnimation
{
    Instant,
    SmoothSlide,
    StaggerCascade
}

public sealed partial class ControlCenterCustomTile : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N")[..8];
    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private string _subtitle = "Atalho";
    [ObservableProperty] private string _targetPath = string.Empty;
    [ObservableProperty] private string _arguments = string.Empty;
    [ObservableProperty] private string _iconGlyph = "\uE71D";
    [ObservableProperty] private string _accentHex = "#C4B5FD";
}

public enum MarqueeDirection
{
    RightToLeft,
    LeftToRight
}

public enum MarqueePlacement
{
    Center,
    Left,
    Right,
    TopBand,
    BottomBand
}

public enum MascotFaceStyle
{
    CyberBuddy,
    KawaiiCat,
    PixelRetro,
    MinimalHalo,
    HappyBot,
    CyclopsNeon,
    CyberNinja,
    AstroHelmet,
    CoolShades,
    CyberFox,
    SleepyCozy,
    DevilImp
}

public enum MascotAnimationStyle
{
    Breathing,
    Floating,
    Energetic,
    ZenCalm,
    DiscoBounce,
    OrbitTilt,
    None
}

public enum MascotSoundPack
{
    CyberCompanion,
    Retro8Bit,
    KawaiiBell,
    SciFiDroid,
    SoftLoFi,
    OrganicFlute,
    CrystalMarimba,
    MechaTitan,
    BubblePop,
    LaserSynth,
    MusicBox,
    SpaceWhale
}

public enum MascotMusicMotionStyle
{
    HeadBob,
    FullDance,
    GrooveSway,
    BounceBeat,
    HypnoticSpin,
    None
}

public enum MascotMusicEffectStyle
{
    EqualizerHalo,
    PulseRings,
    FloatingNotes,
    RainbowGlow,
    AllEffects,
    None
}

public enum MascotReactionAction
{
    HappyJump,
    WinkChirp,
    CuriousPeek,
    BusyWorking,
    Celebrate,
    SpinHead,
    HeartBurst,
    MusicVibe,
    SoundOnly,
    None
}

public enum AiProviderKind
{
    OpenAiCompatible,
    GeminiNative,
    Anthropic
}

public sealed partial class PinnedApp : ObservableObject
{
    [ObservableProperty] private string _id = Guid.NewGuid().ToString("N")[..8];
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _targetPath = string.Empty;
    [ObservableProperty] private string _arguments = string.Empty;
    [ObservableProperty] private string _workingDirectory = string.Empty;
    [ObservableProperty] private string _iconGlyph = "\uE71D";
    [ObservableProperty] private string _accentHex = "#38BDF8";
    [ObservableProperty] private bool _useRealIcon = true;
    [ObservableProperty] private bool _showOnBar = true;
    [ObservableProperty] private string _processName = string.Empty;
    [ObservableProperty] private bool _isRunning;
}

public sealed class AppSettings
{
    // Posicionamento & Multi-Monitor
    public DockEdge Position { get; set; } = DockEdge.Top;
    public int MonitorIndex { get; set; } = 0;
    public bool IsPositionLocked { get; set; } = false;
    public double FloatingX { get; set; } = 120;
    public double FloatingY { get; set; } = 12;
    public double BarThickness { get; set; } = 44;
    public double BarLengthRatio { get; set; } = 0.96; // 0.45 a 1.00 da largura/altura do monitor
    public double EdgeMargin { get; set; } = 8;
    public bool AlwaysOnTop { get; set; } = true;
    public bool HideWhenAppMaximized { get; set; } = true;
    public bool RevealOnEdgeWhenMaximized { get; set; } = true;
    public bool ReserveAppBarSpace { get; set; } = false;
    public bool AutoHide { get; set; } = false;
    public int AutoHideDelayMs { get; set; } = 900;
    public bool NotifyUsbDevices { get; set; } = true;
    public bool NotifyUsbPlaySound { get; set; } = true;
    public double UsbNotificationSeconds { get; set; } = 4.5;
    public bool StartWithWindows { get; set; } = false;

    // Tema, Glass & Backdrop (Aparência padrão Velvet Pill exata da imagem de referência)
    public string ThemeId { get; set; } = "velvet-pill";
    public BackdropKind Backdrop { get; set; } = BackdropKind.DesktopAcrylic;
    public double CornerRadius { get; set; } = 22;
    public double SurfaceOpacity { get; set; } = 0.95;
    public bool ShowSpecularSheen { get; set; } = false;

    // Customização de Bordas & Neon
    public BarBorderStyle BarBorderStyle { get; set; } = BarBorderStyle.PillGlassRim;
    public string BorderPrimaryHex { get; set; } = "#8B74B8";
    public string BorderSecondaryHex { get; set; } = "#6F5A9E";
    public string BorderTertiaryHex { get; set; } = "#9D84CC";
    public double BorderThickness { get; set; } = 1.5;
    public double BorderOpacity { get; set; } = 0.86;
    public NeonAnimationMode NeonMode { get; set; } = NeonAnimationMode.StaticGlow;
    public double NeonSpeed { get; set; } = 1.0;        // 0.2 a 4.0
    public double NeonIntensity { get; set; } = 0.42;   // 0.0 a 1.5
    public double BorderGlowSpread { get; set; } = 1.25; // 0.5 a 3.0
    public double BorderInnerRimOpacity { get; set; } = 0.42; // 0.0 a 1.0
    public bool BorderShowOuterShadow { get; set; } = true;
    public double BorderShadowOpacity { get; set; } = 0.45; // 0.0 a 1.0

    // Animações e Efeitos Gerais do Menu
    public MenuOpenAnimation MenuOpenAnimation { get; set; } = MenuOpenAnimation.SpringPop;
    public double MenuAnimationSpeed { get; set; } = 1.0; // 0.4 a 2.0
    public MenuHoverEffect MenuHoverEffect { get; set; } = MenuHoverEffect.SoftScale;
    public double MenuHoverScale { get; set; } = 1.14; // 1.0 a 1.35
    public MenuClickEffect MenuClickEffect { get; set; } = MenuClickEffect.Bounce;
    public InlineTrayAnimation InlineTrayAnimation { get; set; } = InlineTrayAnimation.StaggerCascade;
    public bool EnableMouseSpotlight { get; set; } = true;
    public bool EnableAmbientAurora { get; set; } = false;
    public double AmbientAuroraOpacity { get; set; } = 0.18;
    public bool EnablePopupAnimations { get; set; } = true;

    // Central de Ações (100% configurável e extensível)
    public int ControlCenterColumns { get; set; } = 3;
    public double ControlCenterWidth { get; set; } = 448;
    public ControlCenterTileStyle ControlCenterTileStyle { get; set; } = ControlCenterTileStyle.GlassCards;
    public bool ControlCenterShowAudioSliders { get; set; } = true;
    public bool ControlCenterShowMediaCard { get; set; } = true;
    public bool ControlCenterShowSystemFooter { get; set; } = true;
    public List<string> ControlCenterTileIds { get; set; } = CreateDefaultControlCenterTileIds();
    public List<ControlCenterCustomTile> ControlCenterCustomTiles { get; set; } = [];

    // Dock estilo macOS, Gaveta de Apps & Expansão Inteligente
    public bool CollapseAppsToDrawer { get; set; } = true;
    public bool AutoExpandBarForApps { get; set; } = true;
    public int MaxVisibleDockApps { get; set; } = 8;
    public bool EnableDockMagnification { get; set; } = true;
    public double BaseIconSize { get; set; } = 32;
    public double MaxMagnificationScale { get; set; } = 1.45;
    public double MagnificationRadius { get; set; } = 130;
    public double SpringStiffness { get; set; } = 0.22;
    public double SpringDamping { get; set; } = 0.72;
    public bool EnableLaunchBounce { get; set; } = true;
    public bool ShowRunningIndicators { get; set; } = true;

    // Estilo, Espaçamento, Contornos & Tema dos Ícones (Limpo Lavanda igual à imagem)
    public IconContainerStyle IconContainerStyle { get; set; } = IconContainerStyle.CleanFloating;
    public IconVisualType IconVisualType { get; set; } = IconVisualType.MonochromeGlyph;
    public IconColorTheme IconColorTheme { get; set; } = IconColorTheme.Lavender;
    public string CustomIconColorHex { get; set; } = "#BFA8F9";
    public double IconSpacing { get; set; } = 10;
    public double BarSectionSpacing { get; set; } = 12;
    public double IconCornerRadius { get; set; } = 8;
    public double IconBorderThickness { get; set; } = 0.0;
    public double IconBackgroundOpacity { get; set; } = 0.0;

    // Ordem livre dos módulos da barra (reorganizar e reposicionar tudo!)
    public List<string> BarModuleOrder { get; set; } = CreateDefaultBarModuleOrder();

    // Ícones de Ações Rápidas (esquerda + direita — exatamente como na imagem)
    public List<string> LeftQuickActionIds { get; set; } = CreateDefaultLeftQuickActionIds();
    public List<string> QuickActionIds { get; set; } = CreateDefaultQuickActionIds();

    // Versão do perfil visual (4 = aparência Velvet Pill limpa + apenas 1 lista de apps sem duplicação)
    public const int CurrentVisualProfileVersion = 4;
    public int VisualProfileVersion { get; set; } = 0;

    // Módulos visíveis
    public bool ShowLeftQuickActions { get; set; } = true;
    public bool ShowPowerButton { get; set; } = true;
    public bool CompactRightChevronOnly { get; set; } = true;
    public bool ShowDragHandle { get; set; } = false;
    public bool ShowBrandButton { get; set; } = false;
    public bool ShowAppDrawerButton { get; set; } = false; // Já incluso no grupo da imagem via "appdrawer" (e ativável isolado também!)
    public bool ShowDock { get; set; } = true;
    public bool ShowMarquee { get; set; } = false;
    public bool MarqueeOnlyMode { get; set; } = false;
    public bool ShowQuickToggles { get; set; } = true;
    public bool ShowSearchButton { get; set; } = false;
    public bool ShowAiButton { get; set; } = false;
    public bool ShowSystemStats { get; set; } = true;
    public bool ShowClock { get; set; } = true;
    public bool ShowDateInClock { get; set; } = true;
    public bool ShowSeconds { get; set; } = true;
    public bool ShowBarControls { get; set; } = true;

    // Teclas de Atalho Globais (funcionam em qualquer tela do Windows)
    public bool EnableGlobalHotkeys { get; set; } = true;
    public bool HotkeySearchEnabled { get; set; } = true;
    public string HotkeySearch { get; set; } = "Alt+Space";
    public bool HotkeyAiEnabled { get; set; } = true;
    public string HotkeyAi { get; set; } = "Ctrl+Alt+I";
    public bool HotkeyAppDrawerEnabled { get; set; } = true;
    public string HotkeyAppDrawer { get; set; } = "Alt+G";
    public bool HotkeyControlCenterEnabled { get; set; } = true;
    public string HotkeyControlCenter { get; set; } = "Ctrl+Alt+C";
    public bool HotkeyToggleMinimizeEnabled { get; set; } = true;
    public string HotkeyToggleMinimize { get; set; } = "Ctrl+Alt+M";
    public bool HotkeySettingsEnabled { get; set; } = true;
    public string HotkeySettings { get; set; } = "Ctrl+Alt+S";
    public bool HotkeyMediaPlayPauseEnabled { get; set; } = true;
    public string HotkeyMediaPlayPause { get; set; } = "Ctrl+Alt+P";
    public bool HotkeyToggleDarkModeEnabled { get; set; } = false;
    public string HotkeyToggleDarkMode { get; set; } = "Ctrl+Alt+D";
    public bool HotkeyToggleMicEnabled { get; set; } = false;
    public string HotkeyToggleMic { get; set; } = "Ctrl+Alt+K";
    public bool HotkeyScreenshotEnabled { get; set; } = false;
    public string HotkeyScreenshot { get; set; } = "Ctrl+Alt+X";
    public bool HotkeyClipboardEnabled { get; set; } = true;
    public string HotkeyClipboard { get; set; } = "Ctrl+Alt+V";
    public bool HotkeyTimerEnabled { get; set; } = true;
    public string HotkeyTimer { get; set; } = "Ctrl+Alt+T";
    public bool HotkeyScreenSelectEnabled { get; set; } = true;
    public string HotkeyScreenSelect { get; set; } = "Ctrl+Alt+R";
    public bool HotkeyReadScreenEnabled { get; set; } = true;
    public string HotkeyReadScreen { get; set; } = "Ctrl+Alt+L";
    public bool HotkeyVoiceCommandEnabled { get; set; } = true;
    public string HotkeyVoiceCommand { get; set; } = "Ctrl+Alt+F";

    // Voz Natural, Leitura de Ecrã (OCR) & Comandos de Voz
    public string VoiceNameId { get; set; } = string.Empty;
    public double VoiceSpeakingRate { get; set; } = 1.05;
    public double VoiceVolume { get; set; } = 0.95;
    public bool VoiceSpeakReplies { get; set; } = true;
    public bool VoiceAutoSpeakAiGuess { get; set; } = true;

    // Robô Vivo (Modo Minimizado)
    public bool MascotEnabled { get; set; } = true;
    public bool MascotSoundEnabled { get; set; } = true;
    public MascotSoundPack MascotSoundPack { get; set; } = MascotSoundPack.CyberCompanion;
    public double MascotDiameter { get; set; } = 124;
    public double MascotX { get; set; } = -1;
    public double MascotY { get; set; } = -1;
    public MascotFaceStyle MascotFaceStyle { get; set; } = MascotFaceStyle.CyberBuddy;
    public MascotAnimationStyle MascotIdleAnimation { get; set; } = MascotAnimationStyle.Breathing;
    public bool MascotFollowMouse { get; set; } = true;
    public bool MascotBlinkEnabled { get; set; } = true;
    public bool MascotNeonRingEnabled { get; set; } = true;
    public double MascotGlowIntensity { get; set; } = 1.0;       // 0.0 a 2.0
    public double MascotGlassSheenOpacity { get; set; } = 0.35;  // 0.0 a 1.0
    public double MascotRingThickness { get; set; } = 2.6;       // 0.5 a 6.0
    public double MascotRingOpacity { get; set; } = 1.0;         // 0.0 a 1.0
    public double MascotInnerRimOpacity { get; set; } = 0.45;    // 0.0 a 1.0
    public bool MascotShadowEnabled { get; set; } = true;
    public double MascotShadowOpacity { get; set; } = 0.55;      // 0.0 a 1.0
    public double MascotShadowSpread { get; set; } = 1.0;        // 0.4 a 2.0
    public string MascotBodyColorHex { get; set; } = "#E2E8F0";
    public string MascotVisorColorHex { get; set; } = "#0F172A";
    public string MascotEyeColorHex { get; set; } = "#00E5FF";
    public string MascotAccentColorHex { get; set; } = "#A855F7";
    public string MascotCheekColorHex { get; set; } = "#EC4899";

    // Interação do Robô com Música / Vídeo & Cronômetro
    public bool MascotReactToMusic { get; set; } = true;
    public bool MascotShowTimerCountdown { get; set; } = true;
    public MascotMusicMotionStyle MascotMusicMotion { get; set; } = MascotMusicMotionStyle.FullDance;
    public MascotMusicEffectStyle MascotMusicEffect { get; set; } = MascotMusicEffectStyle.AllEffects;
    public double MascotMusicSensitivity { get; set; } = 1.4;
    public bool MascotMusicHeadphones { get; set; } = true;

    // Controlador de Mídia Global do Windows (SMTC) na Barra
    public bool ShowMediaModuleOnBar { get; set; } = true;
    public bool ShowMediaOnlyWhenPlaying { get; set; } = true;
    public bool ShowMediaControlButtons { get; set; } = true;
    public bool ShowMediaArtist { get; set; } = true;
    public double MediaMaxTitleWidth { get; set; } = 190;

    // Ações & Reações Configuráveis do Robô
    public bool MascotReactOnMouseClick { get; set; } = true;
    public MascotReactionAction MascotMouseClickAction { get; set; } = MascotReactionAction.HappyJump;
    public bool MascotReactOnFileSelected { get; set; } = true;
    public MascotReactionAction MascotFileSelectedAction { get; set; } = MascotReactionAction.CuriousPeek;
    public bool MascotReactOnFileCopying { get; set; } = true;
    public MascotReactionAction MascotFileCopyingAction { get; set; } = MascotReactionAction.BusyWorking;
    public bool MascotReactOnCopyFinished { get; set; } = true;
    public MascotReactionAction MascotCopyFinishedAction { get; set; } = MascotReactionAction.Celebrate;

    // Letreiro (Marquee)
    public List<string> MarqueeMessages { get; set; } =
    [
        "✨ RRZC BAR • Liquid Glass + Bordas Neon aceleradas via Win2D",
        "🖱️ Segure Alt ou use a alça lateral para arrastar a barra livremente entre monitores",
        "📌 Clique em + ou use o menu para escolher apps instalados na RRZC BAR",
        "🤖 Pesquisa por categorias, Assistente de IA e Boneco Vivo ao minimizar"
    ];
    public MarqueePlacement MarqueePlacement { get; set; } = MarqueePlacement.Center;
    public MarqueeDirection MarqueeDirection { get; set; } = MarqueeDirection.RightToLeft;
    public double MarqueeSpeedPxPerSec { get; set; } = 56;
    public string MarqueeFontFamily { get; set; } = "Segoe UI Variable Text";
    public double MarqueeFontSize { get; set; } = 12.5;
    public string MarqueeTextColorHex { get; set; } = string.Empty;
    public double MarqueeBackgroundOpacity { get; set; } = 0.14;
    public string MarqueeSeparator { get; set; } = "   ✦   ";
    public bool MarqueePauseOnHover { get; set; } = true;
    public bool MarqueeIncludeSystemStats { get; set; } = true;
    public bool MarqueePaused { get; set; } = false;

    // Pesquisa & IA
    public string WebSearchUrlTemplate { get; set; } = "https://www.google.com/search?q={0}";
    public string AiProviderPresetId { get; set; } = "openai";
    public AiProviderKind AiProviderKind { get; set; } = AiProviderKind.OpenAiCompatible;
    public string AiBaseUrl { get; set; } = "https://api.openai.com/v1/chat/completions";
    public string AiModel { get; set; } = "gpt-4o-mini";
    public string AiEncryptedApiKey { get; set; } = string.Empty;
    public string AiSystemPrompt { get; set; } =
        "Você é o assistente de IA integrado na RRZC BAR para Windows 11. Responda em português de forma clara, direta e útil.";
    public double AiTemperature { get; set; } = 0.6;
    public int AiMaxTokens { get; set; } = 1024;

    // Apps fixados padrão
    public List<PinnedApp> PinnedApps { get; set; } = CreateDefaultPinnedApps();

    public static List<string> CreateDefaultBarModuleOrder() =>
    [
        "leftactions",
        "media",
        "marquee",
        "power",
        "stats",
        "clock",
        "quickactions",
        "controls",
        "dock",
        "drawer",
        "search",
        "ai",
        "drag",
        "brand"
    ];

    public static List<string> CreateDefaultLeftQuickActionIds() =>
    [
        "controlcenter",
        "volume",
        "battery",
        "notifications",
        "media"
    ];

    public static List<string> CreateDefaultQuickActionIds() =>
    [
        "terminal",
        "darkmode",
        "mic",
        "clipboard",
        "cloud",
        "update",
        "language",
        "wifi",
        "bluetooth",
        "airplane",
        "screenshot",
        "appdrawer",
        "timer",
        "trash",
        "explorer",
        "pictures"
    ];

    public static readonly IReadOnlyList<(string Id, string Label, string Glyph)> AllQuickActionCatalog =
    [
        ("volume", "Volume % (Áudio)", "\uE767"),
        ("battery", "Bateria %", "\uE83F"),
        ("notifications", "Notificações", "\uEA8F"),
        ("media", "Música / Play-Pause", "\uE8D6"),
        ("power", "Menu Energia", "\uE7E8"),
        ("terminal", "Terminal (C:\\)", "\uE756"),
        ("darkmode", "Modo Escuro / Claro", "\uE793"),
        ("mic", "Microfone", "\uE720"),
        ("clipboard", "Área de Transferência (Histórico)", "\uE77F"),
        ("notes", "Bloco de Notas", "\uE70B"),
        ("cloud", "OneDrive / Nuvem", "\uE753"),
        ("update", "Windows Update", "\uE895"),
        ("language", "Idioma (PT)", "\uE775"),
        ("wifi", "Wi-Fi", "\uE701"),
        ("bluetooth", "Bluetooth", "\uE702"),
        ("airplane", "Modo Avião", "\uE709"),
        ("screenshot", "Captura de Tela / Câmera", "\uE722"),
        ("appdrawer", "Gaveta de Apps (⊞)", "\uF0E2"),
        ("timer", "Timer / Cronômetro / Pomodoro", "\uE916"),
        ("trash", "Lixeira", "\uE74D"),
        ("explorer", "Explorador de Arquivos", "\uE8B7"),
        ("pictures", "Pasta Imagens", "\uE91B"),
        ("screenread", "Ler Ecrã / Selecionar (OCR + Voz)", "\uE767"),
        ("voice", "Comandos de Voz & IA Falada", "\uE720"),
        ("controlcenter", "Central de Controle", "\uE9E9")
    ];

    public static List<string> CreateDefaultControlCenterTileIds() =>
    [
        "wifi",
        "bluetooth",
        "airplane",
        "darkmode",
        "mic",
        "camera",
        "hotspot",
        "location",
        "powersaver",
        "screenshot",
        "clipboard",
        "timer"
    ];

    public static readonly IReadOnlyList<(string Id, string Label, string Glyph, string Category)> AllControlCenterTilesCatalog =
    [
        ("wifi", "Wi-Fi", "\uE701", "Conectividade"),
        ("bluetooth", "Bluetooth", "\uE702", "Conectividade"),
        ("airplane", "Modo Avião", "\uE709", "Conectividade"),
        ("hotspot", "Hotspot Móvel", "\uE704", "Conectividade"),
        ("location", "Localização", "\uE707", "Privacidade"),
        ("camera", "Câmera", "\uE714", "Privacidade"),
        ("mic", "Microfone", "\uE720", "Áudio"),
        ("darkmode", "Modo Escuro", "\uE708", "Visual"),
        ("powersaver", "Economia de Energia", "\uE83F", "Energia"),
        ("screenshot", "Capturar Tela", "\uE722", "Ações"),
        ("clipboard", "Área de Transferência", "\uE77F", "RRZC BAR"),
        ("timer", "Timer / Cronômetro", "\uE916", "RRZC BAR"),
        ("screenread", "Ler Ecrã / Selecionar (OCR)", "\uE767", "Voz & Ecrã"),
        ("voice", "Comandos de Voz / IA", "\uE720", "Voz & Ecrã"),
        ("appdrawer", "Gaveta de Apps", "\uF0E2", "RRZC BAR"),
        ("search", "Pesquisa Rápida", "\uE721", "RRZC BAR"),
        ("ai", "Assistente de IA", "\uE99A", "RRZC BAR"),
        ("terminal", "Terminal", "\uE756", "Sistema"),
        ("explorer", "Explorador", "\uE8B7", "Sistema"),
        ("notepad", "Bloco de Notas", "\uE70B", "Sistema"),
        ("trash", "Lixeira", "\uE74D", "Sistema"),
        ("notifications", "Notificações", "\uEA8F", "Sistema"),
        ("update", "Windows Update", "\uE895", "Sistema"),
        ("lock", "Bloquear PC", "\uE72E", "Energia"),
        ("settings", "Configurações", "\uE713", "RRZC BAR")
    ];

    public static readonly IReadOnlyList<(string Id, string Label)> AllBarModulesCatalog =
    [
        ("leftactions", "Ações da Esquerda (Volume / Bateria / Sino / Música)"),
        ("media", "Player de Mídia (só quando tocando)"),
        ("marquee", "Letreiro (Marquee)"),
        ("power", "Botão Energia (⏻)"),
        ("stats", "Telemetria (CPU / RAM)"),
        ("clock", "Data & Relógio"),
        ("quickactions", "Ícones de Ações Rápidas (Direita)"),
        ("controls", "Controles / Minimizar (⌃)"),
        ("dock", "Dock de Apps Fixados"),
        ("drawer", "Botão Extra Gaveta de Apps (⊞)"),
        ("search", "Botão Pesquisa Rápida"),
        ("ai", "Botão Assistente de IA"),
        ("drag", "Alça de Arraste"),
        ("brand", "Botão Menu RRZC BAR")
    ];

    public static List<PinnedApp> CreateDefaultPinnedApps() =>
    [
        new() { Id = "explorer", Name = "Explorador", TargetPath = "explorer.exe", IconGlyph = "\uE8B7", AccentHex = "#F59E0B", UseRealIcon = true, ProcessName = "explorer" },
        new() { Id = "edge", Name = "Edge", TargetPath = "msedge.exe", IconGlyph = "\uE774", AccentHex = "#0EA5E9", UseRealIcon = true, ProcessName = "msedge" },
        new() { Id = "terminal", Name = "Terminal", TargetPath = "wt.exe", IconGlyph = "\uE756", AccentHex = "#10B981", UseRealIcon = true, ProcessName = "WindowsTerminal" },
        new() { Id = "notepad", Name = "Bloco de Notas", TargetPath = "notepad.exe", IconGlyph = "\uE70B", AccentHex = "#60A5FA", UseRealIcon = true, ProcessName = "Notepad" },
        new() { Id = "calc", Name = "Calculadora", TargetPath = "calc.exe", IconGlyph = "\uE8EF", AccentHex = "#8B5CF6", UseRealIcon = true, ProcessName = "CalculatorApp" },
        new() { Id = "taskmgr", Name = "Ger. Tarefas", TargetPath = "taskmgr.exe", IconGlyph = "\uE9D9", AccentHex = "#06B6D4", UseRealIcon = true, ProcessName = "Taskmgr" },
        new() { Id = "settings", Name = "Configurações", TargetPath = "ms-settings:", IconGlyph = "\uE713", AccentHex = "#64748B", UseRealIcon = false, ProcessName = "SystemSettings" }
    ];
}


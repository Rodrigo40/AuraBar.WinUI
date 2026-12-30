namespace AuraBar.WinUI.Core.Models;

public sealed record ThemeProfile(
    string Id,
    string Name,
    string Description,
    string ResourceDictionaryUri,
    bool IsLightTheme,
    BackdropKind RecommendedBackdrop,
    string SurfaceStartHex,
    string SurfaceEndHex,
    string BorderPrimaryHex,
    string BorderSecondaryHex,
    string BorderTertiaryHex,
    string ForegroundHex,
    string MutedForegroundHex,
    NeonAnimationMode DefaultNeonMode,
    double RecommendedCornerRadius = 20)
{
    public static IReadOnlyList<ThemeProfile> Presets { get; } =
    [
        new(
            Id: "velvet-pill",
            Name: "Velvet Pill (Ametista)",
            Description: "Barra pílula roxo-crepúsculo profundo com ícones lavanda e brilho ametista suave",
            ResourceDictionaryUri: "ms-appx:///Themes/VelvetPillTheme.xaml",
            IsLightTheme: false,
            RecommendedBackdrop: BackdropKind.DesktopAcrylic,
            SurfaceStartHex: "#EB24183D",
            SurfaceEndHex: "#F0161028",
            BorderPrimaryHex: "#9D7BFF",
            BorderSecondaryHex: "#C4B5FD",
            BorderTertiaryHex: "#6D4AFF",
            ForegroundHex: "#F8FAFC",
            MutedForegroundHex: "#C4B5FD",
            DefaultNeonMode: NeonAnimationMode.StaticGlow,
            RecommendedCornerRadius: 26),

        new(
            Id: "midnight-amethyst",
            Name: "Midnight Violet",
            Description: "Obsidiana violeta ultra-escura com brilho respiratório ametista e ciano",
            ResourceDictionaryUri: "ms-appx:///Themes/MidnightAmethystTheme.xaml",
            IsLightTheme: false,
            RecommendedBackdrop: BackdropKind.DesktopAcrylic,
            SurfaceStartHex: "#F2120C21",
            SurfaceEndHex: "#F40B0816",
            BorderPrimaryHex: "#A78BFA",
            BorderSecondaryHex: "#38BDF8",
            BorderTertiaryHex: "#EC4899",
            ForegroundHex: "#F8FAFC",
            MutedForegroundHex: "#A78BFA",
            DefaultNeonMode: NeonAnimationMode.Breathing,
            RecommendedCornerRadius: 24),

        new(
            Id: "liquid-glass",
            Name: "Liquid Glass",
            Description: "Vidro translúcido cristalino com brilho especular e reflexo luminoso",
            ResourceDictionaryUri: "ms-appx:///Themes/LiquidGlassTheme.xaml",
            IsLightTheme: false,
            RecommendedBackdrop: BackdropKind.LiquidGlass,
            SurfaceStartHex: "#7A16243E",
            SurfaceEndHex: "#5C0C1426",
            BorderPrimaryHex: "#5CE1E6",
            BorderSecondaryHex: "#60A5FA",
            BorderTertiaryHex: "#C084FC",
            ForegroundHex: "#F8FAFC",
            MutedForegroundHex: "#CBD5E1",
            DefaultNeonMode: NeonAnimationMode.ChromaFlow),

        new(
            Id: "dark-frosted",
            Name: "Dark Frosted",
            Description: "Acrílico escuro fosco, elegante e discreto para foco",
            ResourceDictionaryUri: "ms-appx:///Themes/DarkFrostedTheme.xaml",
            IsLightTheme: false,
            RecommendedBackdrop: BackdropKind.DesktopAcrylic,
            SurfaceStartHex: "#BA11151E",
            SurfaceEndHex: "#C80A0D14",
            BorderPrimaryHex: "#64748B",
            BorderSecondaryHex: "#38BDF8",
            BorderTertiaryHex: "#94A3B8",
            ForegroundHex: "#F1F5F9",
            MutedForegroundHex: "#94A3B8",
            DefaultNeonMode: NeonAnimationMode.Breathing),

        new(
            Id: "minimalist",
            Name: "Minimalist",
            Description: "Superfície Mica limpa de alto contraste sem distrações",
            ResourceDictionaryUri: "ms-appx:///Themes/MinimalistTheme.xaml",
            IsLightTheme: false,
            RecommendedBackdrop: BackdropKind.Mica,
            SurfaceStartHex: "#CC18181B",
            SurfaceEndHex: "#CC121215",
            BorderPrimaryHex: "#52525B",
            BorderSecondaryHex: "#A1A1AA",
            BorderTertiaryHex: "#71717A",
            ForegroundHex: "#FAFAFA",
            MutedForegroundHex: "#A1A1AA",
            DefaultNeonMode: NeonAnimationMode.StaticGlow),

        new(
            Id: "cyberpunk-neon",
            Name: "Cyberpunk Neon",
            Description: "Glow intenso ciano-magenta com fluxo RGB reativo de alta energia",
            ResourceDictionaryUri: "ms-appx:///Themes/CyberpunkNeonTheme.xaml",
            IsLightTheme: false,
            RecommendedBackdrop: BackdropKind.LiquidGlass,
            SurfaceStartHex: "#A8090B1A",
            SurfaceEndHex: "#B8140826",
            BorderPrimaryHex: "#00F5FF",
            BorderSecondaryHex: "#FF00E5",
            BorderTertiaryHex: "#FFE600",
            ForegroundHex: "#F8FAFC",
            MutedForegroundHex: "#E879F9",
            DefaultNeonMode: NeonAnimationMode.ChromaFlow),

        new(
            Id: "light-acrylic",
            Name: "Light Acrylic",
            Description: "Vidro acrílico claro luminoso adaptado ao Fluent Design 2 Light",
            ResourceDictionaryUri: "ms-appx:///Themes/LightAcrylicTheme.xaml",
            IsLightTheme: true,
            RecommendedBackdrop: BackdropKind.DesktopAcrylic,
            SurfaceStartHex: "#CCF8FAFC",
            SurfaceEndHex: "#B8E2E8F0",
            BorderPrimaryHex: "#0284C7",
            BorderSecondaryHex: "#6366F1",
            BorderTertiaryHex: "#06B6D4",
            ForegroundHex: "#0F172A",
            MutedForegroundHex: "#475569",
            DefaultNeonMode: NeonAnimationMode.HoverReactive)
    ];

    public static ThemeProfile GetById(string? id)
        => Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
           ?? Presets[0];
}


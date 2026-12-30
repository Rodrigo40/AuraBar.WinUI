using System.Globalization;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Aplica perfis de tema (Liquid Glass, Dark Frosted, Minimalist, Cyberpunk Neon, Light Acrylic)
/// carregando ResourceDictionaries dedicados e atualizando pincéis dinâmicos em tempo real.
/// </summary>
public sealed class ThemeService : IThemeService
{
    private ResourceDictionary? _activeThemeDictionary;

    public ThemeProfile ActiveTheme { get; private set; } = ThemeProfile.Presets[0];
    public event Action<ThemeProfile>? ThemeApplied;

    public void Apply(AppSettings settings)
    {
        var profile = ThemeProfile.GetById(settings.ThemeId);
        ActiveTheme = profile;

        var appResources = Application.Current?.Resources;
        if (appResources != null)
        {
            try
            {
                if (_activeThemeDictionary != null)
                    appResources.MergedDictionaries.Remove(_activeThemeDictionary);

                _activeThemeDictionary = new ResourceDictionary
                {
                    Source = new Uri(profile.ResourceDictionaryUri)
                };
                appResources.MergedDictionaries.Add(_activeThemeDictionary);
            }
            catch
            {
                // Mantém recursos dinâmicos programáticos abaixo mesmo se o URI falhar
            }

            Color start = ParseColor(profile.SurfaceStartHex, Color.FromArgb(140, 18, 28, 48));
            Color end = ParseColor(profile.SurfaceEndHex, Color.FromArgb(120, 10, 16, 30));
            byte alphaScale = (byte)Math.Clamp(Math.Round(settings.SurfaceOpacity * 255), 40, 255);
            start = Color.FromArgb((byte)(start.A * alphaScale / 255), start.R, start.G, start.B);
            end = Color.FromArgb((byte)(end.A * alphaScale / 255), end.R, end.G, end.B);

            var surfaceBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            surfaceBrush.GradientStops.Add(new GradientStop { Color = start, Offset = 0.0 });
            surfaceBrush.GradientStops.Add(new GradientStop { Color = end, Offset = 1.0 });

            Color fg = ParseColor(profile.ForegroundHex, Color.FromArgb(255, 248, 250, 252));
            Color muted = ParseColor(profile.MutedForegroundHex, Color.FromArgb(255, 203, 213, 225));
            Color accent = ParseColor(settings.BorderPrimaryHex, Color.FromArgb(255, 0, 229, 255));
            Color accent2 = ParseColor(settings.BorderSecondaryHex, Color.FromArgb(255, 168, 85, 247));

            appResources["AuraSurfaceBrush"] = surfaceBrush;
            appResources["AuraForegroundBrush"] = new SolidColorBrush(fg);
            appResources["AuraMutedBrush"] = new SolidColorBrush(muted);
            appResources["AuraAccentBrush"] = new SolidColorBrush(accent);
            appResources["AuraAccentSecondaryBrush"] = new SolidColorBrush(accent2);
            appResources["AuraCardBrush"] = new SolidColorBrush(
                profile.IsLightTheme
                    ? Color.FromArgb(130, 255, 255, 255)
                    : Color.FromArgb(56, 255, 255, 255));
            appResources["AuraSheenVisibility"] = settings.ShowSpecularSheen ? Visibility.Visible : Visibility.Collapsed;
        }

        ThemeApplied?.Invoke(profile);
    }

    public Color ParseColor(string hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        string clean = hex.Trim().TrimStart('#');
        try
        {
            if (clean.Length == 6)
            {
                byte r = byte.Parse(clean[0..2], NumberStyles.HexNumber);
                byte g = byte.Parse(clean[2..4], NumberStyles.HexNumber);
                byte b = byte.Parse(clean[4..6], NumberStyles.HexNumber);
                return Color.FromArgb(255, r, g, b);
            }
            if (clean.Length == 8)
            {
                byte a = byte.Parse(clean[0..2], NumberStyles.HexNumber);
                byte r = byte.Parse(clean[2..4], NumberStyles.HexNumber);
                byte g = byte.Parse(clean[4..6], NumberStyles.HexNumber);
                byte b = byte.Parse(clean[6..8], NumberStyles.HexNumber);
                return Color.FromArgb(a, r, g, b);
            }
        }
        catch { }
        return fallback;
    }
}


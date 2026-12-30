using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Services;
using AuraBar.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace AuraBar.WinUI.Views;

/// <summary>
/// Janela flutuante completa da Gaveta de Aplicativos (nunca sofre recorte pela altura da barra!).
/// Mostra os apps em grade 4 colunas com ícones reais, busca instantânea, abas e fixação rápida.
/// </summary>
public sealed partial class AppDrawerWindow : Window
{
    private readonly MainBarViewModel _vm;
    private readonly ISettingsService _settings;
    private readonly ISearchService _searchService;
    private readonly IIconService _iconService;
    private readonly ISystemControlService _systemControl;
    private readonly IThemeService _theme;

    private string _activeFilter = "All";
    private bool _syncingSwitch = true;
    private int _gridVersion;
    private bool _isHidden = true;

    public bool IsPopupVisible => !_isHidden;
    public bool AllowRealClose { get; set; }
    public event Action? ManageAppsRequested;
    public event Action? PopupHidden;

    public AppDrawerWindow(
        MainBarViewModel vm,
        ISettingsService settings,
        ISearchService searchService,
        IIconService iconService,
        ISystemControlService systemControl,
        IWindowManagerService windowManager,
        IThemeService theme)
    {
        _vm = vm;
        _settings = settings;
        _searchService = searchService;
        _iconService = iconService;
        _systemControl = systemControl;
        _theme = theme;
        InitializeComponent();

        var cfg = _settings.Current;
        var profile = ThemeProfile.GetById(cfg.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 480, 520);
        windowManager.ApplyBackdrop(this, cfg.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = _theme.ParseColor(cfg.BorderPrimaryHex, Color.FromArgb(255, 139, 116, 184));
        PopupNeon.SecondaryColor = _theme.ParseColor(cfg.BorderSecondaryHex, Color.FromArgb(255, 111, 90, 158));
        PopupNeon.TertiaryColor = _theme.ParseColor(cfg.BorderTertiaryHex, Color.FromArgb(255, 157, 132, 204));
        PopupNeon.BorderStyle = cfg.BarBorderStyle;
        PopupNeon.BorderThicknessValue = cfg.BorderThickness;
        PopupNeon.BorderOpacity = cfg.BorderOpacity;
        PopupNeon.GlowIntensity = Math.Max(0.35, cfg.NeonIntensity);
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

        _syncingSwitch = true;
        DrawerOnlySwitch.IsOn = cfg.CollapseAppsToDrawer;
        _syncingSwitch = false;

        _settings.SettingsChanged += OnSettingsChanged;
        Closed += (_, _) => _settings.SettingsChanged -= OnSettingsChanged;
        Activated += (_, _) => FilterBox.Focus(FocusState.Programmatic);

        RebuildGrid();
    }

    public void ShowPopup()
    {
        _isHidden = false;
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_SHOW);
        Activate();
        MenuAnimationHelper.PlayPopupEntrance(SurfaceBorder, _settings.Current);
        FilterBox.Focus(FocusState.Programmatic);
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
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_HIDE);
        PopupHidden?.Invoke();
    }

    private void OnSettingsChanged(AppSettings cfg)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _syncingSwitch = true;
            DrawerOnlySwitch.IsOn = cfg.CollapseAppsToDrawer;
            _syncingSwitch = false;
            RebuildGrid();
        });
    }

    private void RebuildGrid()
    {
        AppsGrid.Children.Clear();
        AppsGrid.RowDefinitions.Clear();
        AppsGrid.ColumnDefinitions.Clear();

        string q = SearchService.NormalizeText(FilterBox.Text);
        List<(string Name, string Target, string Glyph, string Accent, bool UseReal, bool IsPinned, bool ShowOnBar, PinnedApp? SavedRef)> entries;

        if (_activeFilter == "Installed")
        {
            entries = _searchService.GetDiscoveredApps()
                .Where(x => string.IsNullOrEmpty(q) || SearchService.NormalizeText(x.Name).Contains(q, StringComparison.Ordinal))
                .Take(80)
                .Select(x =>
                {
                    var existing = _settings.Current.PinnedApps.FirstOrDefault(p =>
                        p.TargetPath.Equals(x.Path, StringComparison.OrdinalIgnoreCase) ||
                        p.Name.Equals(x.Name, StringComparison.OrdinalIgnoreCase));
                    return (x.Name, x.Path, existing?.IconGlyph ?? "\uE71D", existing?.AccentHex ?? "#38BDF8", true, existing != null, existing?.ShowOnBar ?? false, existing);
                })
                .ToList();
        }
        else
        {
            entries = _settings.Current.PinnedApps
                .Where(a =>
                {
                    if (_activeFilter == "OnBar" && !a.ShowOnBar) return false;
                    if (_activeFilter == "InDrawer" && a.ShowOnBar) return false;
                    if (!string.IsNullOrEmpty(q) && !SearchService.NormalizeText(a.Name).Contains(q, StringComparison.Ordinal))
                        return false;
                    return true;
                })
                .Select(a => (a.Name, a.TargetPath, a.IconGlyph, a.AccentHex, a.UseRealIcon, true, a.ShowOnBar, (PinnedApp?)a))
                .ToList();
        }

        TitleText.Text = _activeFilter == "Installed"
            ? $"Gaveta • Instalados ({entries.Count})"
            : $"Gaveta de Aplicativos ({_settings.Current.PinnedApps.Count})";

        if (entries.Count == 0)
        {
            AppsGrid.Children.Add(new TextBlock
            {
                Text = "Nenhum aplicativo encontrado nesta aba.",
                Opacity = 0.65,
                FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 36, 0, 36)
            });
            return;
        }

        const int cols = 4;
        for (int c = 0; c < cols; c++)
            AppsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(entries.Count / (double)cols);
        for (int r = 0; r < rows; r++)
            AppsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        int version = ++_gridVersion;
        var deferredIcons = new List<(Border Host, string Target, bool UseReal)>();

        for (int i = 0; i < entries.Count; i++)
        {
            var captured = entries[i];
            var accent = _theme.ParseColor(captured.Accent, Color.FromArgb(255, 196, 181, 253));

            var cardGrid = new Grid();
            var iconHost = new Border
            {
                Width = 42,
                Height = 42,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            // Mostra instantaneamente os primeiros 16 ícones (ou fallback leve + carregamento progressivo p/ 0 travamento)
            if (i < 16 || _activeFilter != "Installed")
            {
                var iconSrc = _iconService.GetIcon(captured.Target, captured.UseReal);
                if (iconSrc != null)
                    iconHost.Child = new Image { Source = iconSrc, Width = 28, Height = 28, Stretch = Stretch.Uniform };
                else
                    iconHost.Child = new FontIcon { Glyph = string.IsNullOrWhiteSpace(captured.Glyph) ? "\uE71D" : captured.Glyph, FontSize = 18, Foreground = new SolidColorBrush(accent) };
            }
            else
            {
                iconHost.Child = new FontIcon { Glyph = string.IsNullOrWhiteSpace(captured.Glyph) ? "\uE71D" : captured.Glyph, FontSize = 18, Foreground = new SolidColorBrush(accent) };
                if (captured.UseReal)
                    deferredIcons.Add((iconHost, captured.Target, true));
            }

            var cardStack = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            cardStack.Children.Add(iconHost);
            cardStack.Children.Add(new TextBlock
            {
                Text = captured.Name,
                FontSize = 11.5,
                FontWeight = Microsoft.UI.Text.FontWeights.Medium,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1,
                MaxWidth = 88
            });

            var appBtn = new Button
            {
                Content = cardStack,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(4, 12, 4, 10),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            ToolTipService.SetToolTip(appBtn, $"Abrir {captured.Name}");
            MenuAnimationHelper.AttachInteractiveEffects(appBtn, () => _settings.Current);
            appBtn.Click += (_, _) =>
            {
                HidePopup();
                if (captured.SavedRef != null)
                    _vm.LaunchApp(captured.SavedRef);
                else
                    _systemControl.LaunchTarget(captured.Target);
            };

            var pinBadgeBtn = new Button
            {
                Width = 22,
                Height = 22,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 4, 0),
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(captured.IsPinned && captured.ShowOnBar
                    ? Color.FromArgb(120, 168, 85, 247)
                    : Color.FromArgb(40, 255, 255, 255)),
                Content = new FontIcon { Glyph = captured.IsPinned ? "\uE840" : "\uE710", FontSize = 10 }
            };
            ToolTipService.SetToolTip(pinBadgeBtn, captured.IsPinned
                ? (captured.ShowOnBar ? "Fixado (clique para remover da barra)" : "Na gaveta (clique para fixar na barra)")
                : "Adicionar aos Meus Apps");
            pinBadgeBtn.Click += (_, _) =>
            {
                if (captured.SavedRef != null)
                {
                    _settings.Update(cfg =>
                    {
                        var match = cfg.PinnedApps.FirstOrDefault(a => a.Id == captured.SavedRef.Id);
                        if (match != null) match.ShowOnBar = !match.ShowOnBar;
                    });
                }
                else
                {
                    _searchService.TogglePinApp(captured.Name, captured.Target, captured.Glyph, captured.Accent);
                }
                RebuildGrid();
            };

            cardGrid.Children.Add(appBtn);
            cardGrid.Children.Add(pinBadgeBtn);

            Grid.SetRow(cardGrid, i / cols);
            Grid.SetColumn(cardGrid, i % cols);
            AppsGrid.Children.Add(cardGrid);
        }

        // Carrega os demais ícones da aba Instalados em lotes leves sem travar a UI
        if (deferredIcons.Count > 0)
        {
            _ = LoadDeferredIconsAsync(version, deferredIcons);
        }
    }

    private async Task LoadDeferredIconsAsync(int version, List<(Border Host, string Target, bool UseReal)> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (version != _gridVersion) return;
            var item = items[i];
            var iconSrc = _iconService.GetIcon(item.Target, item.UseReal);
            if (iconSrc != null && version == _gridVersion)
                item.Host.Child = new Image { Source = iconSrc, Width = 28, Height = 28, Stretch = Stretch.Uniform };

            if (i % 6 == 5)
                await Task.Delay(12);
        }
    }

    private void FilterTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || tb.Tag is not string key) return;
        _activeFilter = key;
        BtnAll.IsChecked = key == "All";
        BtnOnBar.IsChecked = key == "OnBar";
        BtnInDrawer.IsChecked = key == "InDrawer";
        BtnInstalled.IsChecked = key == "Installed";
        RebuildGrid();
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => RebuildGrid();

    private void DrawerOnlySwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_syncingSwitch) return;
        _settings.Update(c => c.CollapseAppsToDrawer = DrawerOnlySwitch.IsOn);
    }

    private void ManageAppsBtn_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
        ManageAppsRequested?.Invoke();
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(RootGrid).Position;
        PopupNeon.SetPointerPosition(pt.X, pt.Y, true);
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
        => PopupNeon.SetPointerPosition(-1, -1, false);

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HidePopup();
}


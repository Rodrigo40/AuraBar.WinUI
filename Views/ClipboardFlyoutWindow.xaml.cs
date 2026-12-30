using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace AuraBar.WinUI.Views;

public sealed partial class ClipboardFlyoutWindow : Window
{
    private readonly ClipboardHistoryService _clipboard;
    private readonly ISettingsService _settings;
    private readonly ISystemControlService _systemControl;
    private readonly ISearchService _searchService;
    private readonly ToggleButton[] _chips;
    private string _activeFilter = "All";
    private bool _isHidden = true;

    public bool IsPopupVisible => !_isHidden;
    public bool AllowRealClose { get; set; }
    public event Action<string>? AskAiRequested;
    public event Action? PopupHidden;

    public ClipboardFlyoutWindow(
        ClipboardHistoryService clipboard,
        ISettingsService settings,
        ISystemControlService systemControl,
        ISearchService searchService,
        IWindowManagerService windowManager,
        IThemeService theme)
    {
        _clipboard = clipboard;
        _settings = settings;
        _systemControl = systemControl;
        _searchService = searchService;
        InitializeComponent();

        _chips = [ChipAll, ChipText, ChipLink, ChipFile, ChipPinned];

        var profile = ThemeProfile.GetById(settings.Current.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 470, 520);
        windowManager.ApplyBackdrop(this, settings.Current.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = theme.ParseColor(settings.Current.BorderPrimaryHex, Color.FromArgb(255, 157, 123, 255));
        PopupNeon.SecondaryColor = theme.ParseColor(settings.Current.BorderSecondaryHex, Color.FromArgb(255, 196, 181, 253));
        PopupNeon.TertiaryColor = theme.ParseColor(settings.Current.BorderTertiaryHex, Color.FromArgb(255, 109, 74, 255));
        PopupNeon.BorderStyle = settings.Current.BarBorderStyle;
        PopupNeon.GlowSpread = settings.Current.BorderGlowSpread;
        PopupNeon.InnerRimOpacity = settings.Current.BorderInnerRimOpacity;
        PopupNeon.AnimationMode = settings.Current.NeonMode == NeonAnimationMode.None ? NeonAnimationMode.StaticGlow : settings.Current.NeonMode;

        _clipboard.HistoryChanged += OnHistoryChanged;
        Closed += (_, _) => _clipboard.HistoryChanged -= OnHistoryChanged;
        Activated += (_, _) => FilterBox.Focus(FocusState.Programmatic);

        RebuildList();
    }

    private void OnHistoryChanged() => DispatcherQueue.TryEnqueue(RebuildList);

    private void FilterChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton clicked || clicked.Tag is not string tag) return;
        _activeFilter = tag;
        foreach (var c in _chips)
            c.IsChecked = ReferenceEquals(c, clicked);
        RebuildList();
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => RebuildList();

    private void RebuildList()
    {
        EntriesStack.Children.Clear();

        string q = SearchService.NormalizeText(FilterBox.Text);
        var items = _clipboard.Entries
            .OrderByDescending(e => e.IsPinned)
            .ThenByDescending(e => e.CopiedAt)
            .Where(e =>
            {
                if (_activeFilter == "Text" && e.Kind != ClipboardEntryKind.Text) return false;
                if (_activeFilter == "Link" && e.Kind != ClipboardEntryKind.Link) return false;
                if (_activeFilter == "File" && e.Kind != ClipboardEntryKind.File) return false;
                if (_activeFilter == "Pinned" && !e.IsPinned) return false;
                if (!string.IsNullOrEmpty(q) &&
                    !SearchService.NormalizeText(e.Content).Contains(q, StringComparison.Ordinal) &&
                    !SearchService.NormalizeText(e.PreviewText).Contains(q, StringComparison.Ordinal))
                    return false;
                return true;
            })
            .ToList();

        EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var entry in items)
        {
            var captured = entry;
            var card = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(captured.IsPinned
                    ? Color.FromArgb(52, 168, 85, 247)
                    : Color.FromArgb(30, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(captured.IsPinned
                    ? Color.FromArgb(130, 196, 181, 253)
                    : Color.FromArgb(35, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8)
            };

            var row = new StackPanel { Spacing = 6 };

            // Linha principal: ícone + texto copiado + hora/tipo
            var topGrid = new Grid { ColumnSpacing = 8 };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ico = new FontIcon { Glyph = captured.IconGlyph, FontSize = 14, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            Grid.SetColumn(ico, 0);
            topGrid.Children.Add(ico);

            var textStack = new StackPanel { Spacing = 2 };
            textStack.Children.Add(new TextBlock
            {
                Text = captured.PreviewText,
                FontSize = 12.5,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            textStack.Children.Add(new TextBlock
            {
                Text = $"{captured.KindBadge} • {captured.TimeFormatted} • {captured.SecondaryPath}",
                FontSize = 10.5,
                Opacity = 0.68,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(textStack, 1);
            topGrid.Children.Add(textStack);

            row.Children.Add(topGrid);

            // Barra de ações possíveis para o item
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };

            Button MakeMiniBtn(string text, string tooltip, RoutedEventHandler onClick)
            {
                var b = new Button
                {
                    Content = text,
                    Padding = new Thickness(8, 3, 8, 3),
                    CornerRadius = new CornerRadius(7),
                    FontSize = 11,
                    Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
                    BorderThickness = new Thickness(0)
                };
                ToolTipService.SetToolTip(b, tooltip);
                b.Click += onClick;
                return b;
            }

            actions.Children.Add(MakeMiniBtn("📋 Copiar", "Colocar de volta na área de transferência", (_, _) =>
            {
                _clipboard.CopyBackToClipboard(captured);
                StatusFooterText.Text = "✅ Copiado novamente para a área de transferência!";
            }));

            actions.Children.Add(MakeMiniBtn(captured.IsPinned ? "📌 Fixado" : "📌 Fixar", "Fixar no topo (não apaga ao limpar)", (_, _) =>
                _clipboard.TogglePin(captured)));

            if (captured.Kind == ClipboardEntryKind.Link)
            {
                actions.Children.Add(MakeMiniBtn("🌐 Abrir Link", "Abrir URL no navegador", (_, _) =>
                {
                    _systemControl.LaunchTarget(captured.SecondaryPath);
                    Close();
                }));
            }
            else if (captured.Kind == ClipboardEntryKind.File)
            {
                actions.Children.Add(MakeMiniBtn("📂 Abrir", "Abrir arquivo", (_, _) =>
                {
                    _systemControl.LaunchTarget(captured.SecondaryPath);
                    Close();
                }));
                actions.Children.Add(MakeMiniBtn("📁 Pasta", "Mostrar no Explorador", (_, _) =>
                {
                    _searchService.OpenContainingFolder(captured.SecondaryPath);
                    Close();
                }));
            }
            else
            {
                actions.Children.Add(MakeMiniBtn("🔎 Web", "Pesquisar texto na Web", (_, _) =>
                {
                    string url = string.Format(_settings.Current.WebSearchUrlTemplate, Uri.EscapeDataString(captured.Content.Trim()));
                    _systemControl.LaunchTarget(url);
                    Close();
                }));
            }

            actions.Children.Add(MakeMiniBtn("🤖 IA", "Enviar para o Assistente de IA", (_, _) =>
            {
                AskAiRequested?.Invoke(captured.Content.Trim());
                Close();
            }));

            actions.Children.Add(MakeMiniBtn("🗑️", "Remover do histórico", (_, _) =>
                _clipboard.Remove(captured)));

            row.Children.Add(actions);
            card.Child = row;
            EntriesStack.Children.Add(card);
        }
    }

    private void ClearBtn_Click(object sender, RoutedEventArgs e)
    {
        _clipboard.ClearUnpinned();
        StatusFooterText.Text = "Histórico não fixado limpo.";
    }

    public void ShowPopup()
    {
        _isHidden = false;
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Interop.NativeMethods.ShowWindow(hwnd, Interop.NativeMethods.SW_SHOW);
        Activate();
        MenuAnimationHelper.PlayPopupEntrance(RootGrid, _settings.Current);
        RebuildList();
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

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HidePopup();

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            HidePopup();
            e.Handled = true;
        }
    }
}


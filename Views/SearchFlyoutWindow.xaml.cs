using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI;

namespace AuraBar.WinUI.Views;

public sealed partial class SearchFlyoutWindow : Window
{
    private readonly SearchFlyoutViewModel _vm;
    private readonly ToggleButton[] _categoryButtons;

    public SearchFlyoutWindow(
        SearchFlyoutViewModel vm,
        ISettingsService settings,
        IWindowManagerService windowManager,
        IThemeService theme)
    {
        _vm = vm;
        InitializeComponent();

        _categoryButtons =
        [
            CatAllBtn, CatAppsBtn, CatFilesBtn, CatImagesBtn,
            CatMusicBtn, CatVideosBtn, CatDocumentsBtn, CatSettingsBtn
        ];

        _vm.CloseRequested += OnCloseRequested;
        _vm.IndexUpdatedNotification += OnIndexUpdated;
        Closed += OnWindowClosed;

        var profile = ThemeProfile.GetById(settings.Current.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 620, 520);
        windowManager.ApplyBackdrop(this, settings.Current.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = theme.ParseColor(settings.Current.BorderPrimaryHex, Color.FromArgb(255, 0, 229, 255));
        PopupNeon.SecondaryColor = theme.ParseColor(settings.Current.BorderSecondaryHex, Color.FromArgb(255, 168, 85, 247));
        PopupNeon.TertiaryColor = theme.ParseColor(settings.Current.BorderTertiaryHex, Color.FromArgb(255, 236, 72, 153));
        PopupNeon.AnimationMode = settings.Current.NeonMode == NeonAnimationMode.None
            ? NeonAnimationMode.StaticGlow
            : settings.Current.NeonMode;

        ResultsList.ItemsSource = _vm.Results;
        _vm.SelectedCategory = SearchCategory.All;
        _vm.Query = string.Empty;
        _vm.RefreshResults();
        SyncResultUiState();

        Activated += (_, _) => SearchBox.Focus(FocusState.Programmatic);
    }

    private void OnCloseRequested() => Close();

    private void OnIndexUpdated()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _vm.RefreshResults();
            SyncResultUiState();
        });
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _vm.CloseRequested -= OnCloseRequested;
        _vm.IndexUpdatedNotification -= OnIndexUpdated;
        _vm.Detach();
    }

    private void SyncResultUiState()
    {
        EmptyStateText.Visibility = _vm.Results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_vm.Results.Count > 0 && ResultsList.SelectedIndex < 0)
            ResultsList.SelectedIndex = 0;

        if (!string.IsNullOrWhiteSpace(_vm.StatusFeedback))
            FooterHintText.Text = _vm.StatusFeedback;
    }

    public void SelectCategory(SearchCategory category)
    {
        string targetTag = category.ToString();
        foreach (var btn in _categoryButtons)
            btn.IsChecked = string.Equals(btn.Tag as string, targetTag, StringComparison.OrdinalIgnoreCase);

        _vm.SelectedCategory = category;
        SyncResultUiState();
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void CategoryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton clicked || clicked.Tag is not string tag) return;
        if (!Enum.TryParse<SearchCategory>(tag, out var category)) return;

        foreach (var btn in _categoryButtons)
            btn.IsChecked = ReferenceEquals(btn, clicked);

        _vm.SelectedCategory = category;
        SyncResultUiState();
        SearchBox.Focus(FocusState.Programmatic);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _vm.Query = SearchBox.Text;
        SyncResultUiState();
        if (_vm.Results.Count > 0)
            ResultsList.SelectedIndex = 0;
    }

    private void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            _vm.SelectedResult = ResultsList.SelectedItem as SearchResultItem ?? _vm.Results.FirstOrDefault();
            _vm.ExecuteSelected();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Down && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Min(ResultsList.Items.Count - 1, ResultsList.SelectedIndex + 1);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Max(0, ResultsList.SelectedIndex - 1);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            e.Handled = true;
        }
    }

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchResultItem item)
            _vm.ExecuteItem(item);
    }

    private void PinToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is SearchResultItem item)
        {
            _vm.TogglePin(item);
            SyncResultUiState();
        }
    }

    private void ResultItem_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement el || el.Tag is not SearchResultItem item) return;

        var menu = new MenuFlyout();

        var openItem = new MenuFlyoutItem { Text = "Abrir", Icon = new FontIcon { Glyph = "\uE8A7" } };
        openItem.Click += (_, _) => _vm.ExecuteItem(item);
        menu.Items.Add(openItem);

        if (item.CanPinToDock)
        {
            var pinItem = new MenuFlyoutItem
            {
                Text = item.IsPinnedToDock ? "Remover da barra" : "Adicionar à barra",
                Icon = new FontIcon { Glyph = item.PinGlyph }
            };
            pinItem.Click += (_, _) =>
            {
                _vm.TogglePin(item);
                SyncResultUiState();
            };
            menu.Items.Add(pinItem);
        }

        if (item.IsFileResult)
        {
            var folderItem = new MenuFlyoutItem
            {
                Text = "Abrir local do arquivo",
                Icon = new FontIcon { Glyph = "\uE8B7" }
            };
            folderItem.Click += (_, _) => _vm.OpenContainingFolder(item);
            menu.Items.Add(folderItem);
        }

        menu.ShowAt(el, e.GetPosition(el));
        e.Handled = true;
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
}

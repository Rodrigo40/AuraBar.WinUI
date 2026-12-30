using System.Collections.ObjectModel;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace AuraBar.WinUI.Views;

public sealed partial class SelectableInstalledApp : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string NormalizedName { get; init; } = string.Empty;
    public string TargetPath { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string IconGlyph { get; init; } = "\uE71D";
    public string AccentHex { get; init; } = "#38BDF8";
    public bool UseRealIcon { get; init; } = true;
    public ImageSource? IconSource { get; init; }
    public Visibility IconVisibility => IconSource != null ? Visibility.Visible : Visibility.Collapsed;
    public Visibility FallbackVisibility => IconSource == null ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty] private bool _isSelected;
}

public sealed partial class InstalledAppsPickerWindow : Window
{
    private readonly ISettingsService _settings;
    private readonly ISearchService _searchService;
    private readonly IIconService _iconService;
    private readonly IntPtr _hwnd;

    private readonly List<SelectableInstalledApp> _allApps = [];
    private readonly ObservableCollection<SelectableInstalledApp> _filteredApps = [];

    public InstalledAppsPickerWindow(
        ISettingsService settings,
        ISearchService searchService,
        IWindowManagerService windowManager,
        IThemeService theme,
        IIconService iconService)
    {
        _settings = settings;
        _searchService = searchService;
        _iconService = iconService;
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);

        var profile = ThemeProfile.GetById(_settings.Current.ThemeId);
        RootGrid.RequestedTheme = profile.IsLightTheme ? ElementTheme.Light : ElementTheme.Dark;
        windowManager.ConfigurePopupWindow(this, 540, 560);
        windowManager.ApplyBackdrop(this, _settings.Current.Backdrop, profile.IsLightTheme);

        PopupNeon.PrimaryColor = theme.ParseColor(_settings.Current.BorderPrimaryHex, Color.FromArgb(255, 0, 229, 255));
        PopupNeon.SecondaryColor = theme.ParseColor(_settings.Current.BorderSecondaryHex, Color.FromArgb(255, 168, 85, 247));
        PopupNeon.TertiaryColor = theme.ParseColor(_settings.Current.BorderTertiaryHex, Color.FromArgb(255, 236, 72, 153));
        PopupNeon.AnimationMode = _settings.Current.NeonMode == NeonAnimationMode.None
            ? NeonAnimationMode.StaticGlow
            : _settings.Current.NeonMode;

        AppsListView.ItemsSource = _filteredApps;

        _searchService.IndexUpdated += OnSearchIndexUpdated;
        Closed += (_, _) => _searchService.IndexUpdated -= OnSearchIndexUpdated;
        Activated += (_, _) => FilterBox.Focus(FocusState.Programmatic);

        LoadApps();
    }

    private void OnSearchIndexUpdated()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_allApps.Count <= _settings.Current.PinnedApps.Count + 2)
                LoadApps();
        });
    }

    private void LoadApps()
    {
        // Preserva escolhas que o usuário já tenha alterado na sessão atual
        var previousSelection = _allApps.ToDictionary(
            a => a.TargetPath,
            a => a.IsSelected,
            StringComparer.OrdinalIgnoreCase);

        _allApps.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Inclui primeiro todos os apps atualmente fixados na RRZC BAR (marcados)
        foreach (var pinned in _settings.Current.PinnedApps)
        {
            string key = string.IsNullOrWhiteSpace(pinned.Name) ? pinned.TargetPath : pinned.Name;
            if (!seen.Add(key)) continue;

            bool isChecked = previousSelection.TryGetValue(pinned.TargetPath, out bool prev) ? prev : true;
            _allApps.Add(new SelectableInstalledApp
            {
                Name = pinned.Name,
                NormalizedName = SearchService.NormalizeText(pinned.Name),
                TargetPath = pinned.TargetPath,
                Subtitle = $"Fixado na barra • {FormatTargetLabel(pinned.TargetPath)}",
                IconGlyph = pinned.IconGlyph,
                AccentHex = pinned.AccentHex,
                UseRealIcon = pinned.UseRealIcon,
                IconSource = _iconService.GetIcon(pinned.TargetPath, pinned.UseRealIcon),
                IsSelected = isChecked
            });
        }

        // 2. Inclui todos os apps descobertos no Windows (Menu Iniciar + Microsoft Store / shell:AppsFolder)
        foreach (var (name, path) in _searchService.GetDiscoveredApps())
        {
            if (!seen.Add(name)) continue;

            bool alreadyPinned = _searchService.IsPinned(path, name);
            bool isChecked = previousSelection.TryGetValue(path, out bool prev) ? prev : alreadyPinned;

            _allApps.Add(new SelectableInstalledApp
            {
                Name = name,
                NormalizedName = SearchService.NormalizeText(name),
                TargetPath = path,
                Subtitle = FormatTargetLabel(path),
                UseRealIcon = true,
                IconSource = _iconService.GetIcon(path, true),
                IsSelected = isChecked
            });
        }

        ApplyFilter();
        UpdateCounts();
    }

    private static string FormatTargetLabel(string targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) return "Aplicativo";
        if (targetPath.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase))
            return "Aplicativo do Windows / Store";
        if (targetPath.StartsWith("ms-", StringComparison.OrdinalIgnoreCase))
            return $"Sistema ({targetPath})";
        return targetPath;
    }

    private void ApplyFilter()
    {
        string norm = SearchService.NormalizeText(FilterBox.Text?.Trim());
        _filteredApps.Clear();

        IEnumerable<SelectableInstalledApp> query = _allApps;
        if (!string.IsNullOrEmpty(norm))
        {
            query = _allApps.Where(a =>
                a.NormalizedName.Contains(norm, StringComparison.Ordinal) ||
                a.TargetPath.Contains(norm, StringComparison.OrdinalIgnoreCase));
        }

        // Mantém selecionados no topo quando não há filtro
        if (string.IsNullOrEmpty(norm))
            query = query.OrderByDescending(a => a.IsSelected).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);
        else
            query = query.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);

        foreach (var item in query)
            _filteredApps.Add(item);

        EmptyAppsText.Text = _allApps.Count == 0
            ? "Carregando aplicativos instalados..."
            : "Nenhum aplicativo corresponde ao filtro.";
        EmptyAppsText.Visibility = _filteredApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateCounts()
    {
        int selected = _allApps.Count(a => a.IsSelected);
        SubtitleText.Text = $"{_allApps.Count} aplicativos encontrados • Marque para adicionar ou desmarque para remover";
        SelectionCountText.Text = $"{selected} selecionado(s) na RRZC BAR";
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void AppsListView_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SelectableInstalledApp app)
        {
            app.IsSelected = !app.IsSelected;
            UpdateCounts();
        }
    }

    private void AppCheckBox_Click(object sender, RoutedEventArgs e) => UpdateCounts();

    private async void BrowseFileBtn_Click(object sender, RoutedEventArgs e)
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
            if (file == null) return;

            string name = Path.GetFileNameWithoutExtension(file.Path);
            if (string.IsNullOrWhiteSpace(name)) name = "Aplicativo";

            var existing = _allApps.FirstOrDefault(a =>
                a.TargetPath.Equals(file.Path, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                existing.IsSelected = true;
            }
            else
            {
                _allApps.Insert(0, new SelectableInstalledApp
                {
                    Name = name,
                    NormalizedName = SearchService.NormalizeText(name),
                    TargetPath = file.Path,
                    Subtitle = file.Path,
                    UseRealIcon = true,
                    IconSource = _iconService.GetIcon(file.Path, true),
                    IsSelected = true
                });
            }

            ApplyFilter();
            UpdateCounts();
        }
        catch { }
    }

    private void ApplyBtn_Click(object sender, RoutedEventArgs e)
    {
        var selectedItems = _allApps.Where(a => a.IsSelected).ToList();

        _settings.Update(cfg =>
        {
            var existingByTarget = cfg.PinnedApps
                .GroupBy(p => p.TargetPath, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var existingByName = cfg.PinnedApps
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var updated = new List<PinnedApp>();

            foreach (var item in selectedItems)
            {
                if (existingByTarget.TryGetValue(item.TargetPath, out var match) ||
                    existingByName.TryGetValue(item.Name, out match))
                {
                    updated.Add(match);
                }
                else
                {
                    updated.Add(new PinnedApp
                    {
                        Id = Guid.NewGuid().ToString("N")[..8],
                        Name = item.Name,
                        TargetPath = item.TargetPath,
                        IconGlyph = item.IconGlyph,
                        AccentHex = item.AccentHex,
                        UseRealIcon = item.UseRealIcon && !item.TargetPath.StartsWith("ms-", StringComparison.OrdinalIgnoreCase),
                        ProcessName = item.TargetPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                            ? string.Empty
                            : Path.GetFileNameWithoutExtension(item.TargetPath)
                    });
                }
            }

            cfg.PinnedApps = updated;
        });

        Close();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e) => Close();

    private void RootGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}


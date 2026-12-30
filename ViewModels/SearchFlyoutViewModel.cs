using System.Collections.ObjectModel;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuraBar.WinUI.ViewModels;

public sealed partial class SearchFlyoutViewModel : ObservableObject
{
    private readonly ISearchService _searchService;

    public ObservableCollection<SearchResultItem> Results { get; } = [];

    [ObservableProperty] private string _query = string.Empty;
    [ObservableProperty] private SearchCategory _selectedCategory = SearchCategory.All;
    [ObservableProperty] private SearchResultItem? _selectedResult;
    [ObservableProperty] private string _statusFeedback = string.Empty;

    public event Action? CloseRequested;
    public event Action? IndexUpdatedNotification;

    public SearchFlyoutViewModel(ISearchService searchService)
    {
        _searchService = searchService;
        _searchService.IndexUpdated += OnIndexUpdated;
        RefreshResults();
    }

    private void OnIndexUpdated()
    {
        IndexUpdatedNotification?.Invoke();
    }

    public void Detach()
    {
        _searchService.IndexUpdated -= OnIndexUpdated;
    }

    partial void OnQueryChanged(string value) => RefreshResults();

    partial void OnSelectedCategoryChanged(SearchCategory value) => RefreshResults();

    public void RefreshResults()
    {
        var items = _searchService.Search(Query, SelectedCategory);
        Results.Clear();
        foreach (var item in items)
            Results.Add(item);

        SelectedResult = Results.FirstOrDefault();
    }

    [RelayCommand]
    public void ExecuteSelected()
    {
        var target = SelectedResult ?? Results.FirstOrDefault();
        if (target == null) return;
        ExecuteItem(target);
    }

    [RelayCommand]
    public void ExecuteItem(SearchResultItem? item)
    {
        if (item == null) return;
        _searchService.Execute(item);
        CloseRequested?.Invoke();
    }

    public void TogglePin(SearchResultItem item)
    {
        if (!item.CanPinToDock) return;
        bool nowPinned = _searchService.TogglePinApp(item.Title, item.Target, item.IconGlyph, item.AccentHex);
        StatusFeedback = nowPinned
            ? $"\"{item.Title}\" adicionado à barra."
            : $"\"{item.Title}\" removido da barra.";
        RefreshResults();
    }

    public void OpenContainingFolder(SearchResultItem item)
    {
        if (!item.IsFileResult) return;
        _searchService.OpenContainingFolder(item.Target);
        CloseRequested?.Invoke();
    }
}

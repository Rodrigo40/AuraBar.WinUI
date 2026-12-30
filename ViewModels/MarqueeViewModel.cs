using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AuraBar.WinUI.ViewModels;

public sealed partial class MarqueeViewModel : ObservableObject
{
    private readonly ISettingsService _settings;

    [ObservableProperty] private string _combinedTickerText = string.Empty;
    [ObservableProperty] private MarqueeDirection _direction = MarqueeDirection.RightToLeft;
    [ObservableProperty] private double _speedPxPerSec = 56;
    [ObservableProperty] private string _fontFamilyName = "Segoe UI Variable Text";
    [ObservableProperty] private double _fontSize = 12.5;
    [ObservableProperty] private string _textColorHex = string.Empty;
    [ObservableProperty] private double _backgroundOpacity = 0.14;
    [ObservableProperty] private bool _pauseOnHover = true;
    [ObservableProperty] private bool _isPaused;

    private string _latestStatsSegment = string.Empty;

    public MarqueeViewModel(ISettingsService settings)
    {
        _settings = settings;
        SyncFromSettings(_settings.Current);
        _settings.SettingsChanged += SyncFromSettings;
    }

    public void SyncFromSettings(AppSettings cfg)
    {
        Direction = cfg.MarqueeDirection;
        SpeedPxPerSec = Math.Clamp(cfg.MarqueeSpeedPxPerSec, 15, 220);
        FontFamilyName = string.IsNullOrWhiteSpace(cfg.MarqueeFontFamily) ? "Segoe UI Variable Text" : cfg.MarqueeFontFamily;
        FontSize = Math.Clamp(cfg.MarqueeFontSize, 10, 20);
        TextColorHex = cfg.MarqueeTextColorHex ?? string.Empty;
        BackgroundOpacity = Math.Clamp(cfg.MarqueeBackgroundOpacity, 0.0, 0.75);
        PauseOnHover = cfg.MarqueePauseOnHover;
        IsPaused = cfg.MarqueePaused;
        RebuildTickerText(cfg);
    }

    public void UpdateSystemStats(SystemStatsSnapshot stats)
    {
        _latestStatsSegment = $"📊 {stats.CompactSummary}";
        if (_settings.Current.MarqueeIncludeSystemStats)
            RebuildTickerText(_settings.Current);
    }

    [RelayCommand]
    public void TogglePause()
    {
        IsPaused = !IsPaused;
        _settings.Update(c => c.MarqueePaused = IsPaused, notify: false);
    }

    private void RebuildTickerText(AppSettings cfg)
    {
        var items = new List<string>();
        if (cfg.MarqueeMessages != null)
        {
            foreach (var msg in cfg.MarqueeMessages)
            {
                if (!string.IsNullOrWhiteSpace(msg))
                    items.Add(msg.Trim());
            }
        }

        if (cfg.MarqueeIncludeSystemStats && !string.IsNullOrWhiteSpace(_latestStatsSegment))
            items.Add(_latestStatsSegment);

        if (items.Count == 0)
            items.Add("✨ RRZC BAR • Smart Dock & Liquid Glass Bar");

        string sep = string.IsNullOrEmpty(cfg.MarqueeSeparator) ? "   ✦   " : cfg.MarqueeSeparator;
        CombinedTickerText = string.Join(sep, items) + sep;
    }
}


using System.Diagnostics;
using System.Globalization;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace AuraBar.WinUI.Views.Controls;

/// <summary>
/// Letreiro (Marquee) animado com duplo buffer contínuo (sem saltos),
/// suporte a direção Esquerda/Direita, velocidade, fonte customizada e pausa ao passar o mouse.
/// </summary>
public sealed partial class MarqueeControl : UserControl
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private MarqueeViewModel? _viewModel;
    private double _offset;
    private double _textWidth = 300;
    private bool _isHovering;
    private bool _hooked;

    public MarqueeControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public void BindViewModel(MarqueeViewModel vm)
    {
        _viewModel = vm;
        ApplyFromViewModel();
        vm.PropertyChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyFromViewModel);
    }

    private void ApplyFromViewModel()
    {
        if (_viewModel == null) return;

        var font = new FontFamily(_viewModel.FontFamilyName);
        TextA.FontFamily = font;
        TextB.FontFamily = font;
        TextA.FontSize = _viewModel.FontSize;
        TextB.FontSize = _viewModel.FontSize;

        // Cor customizada do texto (ou padrão do tema)
        if (TryParseHex(_viewModel.TextColorHex, out var customColor))
        {
            var customBrush = new SolidColorBrush(customColor);
            TextA.Foreground = customBrush;
            TextB.Foreground = customBrush;
        }
        else if (Application.Current.Resources.TryGetValue("AuraForegroundBrush", out var fgObj) && fgObj is Brush fgBrush)
        {
            TextA.Foreground = fgBrush;
            TextB.Foreground = fgBrush;
        }

        byte bgAlpha = (byte)Math.Clamp(Math.Round(_viewModel.BackgroundOpacity * 255.0), 0, 200);
        ClipHost.Background = new SolidColorBrush(Color.FromArgb(bgAlpha, 255, 255, 255));
        ClipHost.BorderThickness = bgAlpha > 4 ? new Thickness(1) : new Thickness(0);

        TextA.Text = _viewModel.CombinedTickerText;
        TextB.Text = _viewModel.CombinedTickerText;

        TextA.Measure(new Size(double.PositiveInfinity, 30));
        _textWidth = Math.Max(120, TextA.DesiredSize.Width + 24);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateClip();
        ApplyFromViewModel();
        if (!_hooked)
        {
            _clock.Restart();
            CompositionTarget.Rendering += OnRendering;
            _hooked = true;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_hooked)
        {
            CompositionTarget.Rendering -= OnRendering;
            _hooked = false;
        }
    }

    private void OnRendering(object? sender, object e)
    {
        double dt = Math.Clamp(_clock.Elapsed.TotalSeconds, 0.001, 0.1);
        _clock.Restart();

        if (_viewModel == null || _textWidth <= 1) return;
        if (_viewModel.IsPaused || (_viewModel.PauseOnHover && _isHovering)) return;

        double delta = _viewModel.SpeedPxPerSec * dt;

        if (_viewModel.Direction == MarqueeDirection.RightToLeft)
        {
            _offset -= delta;
            if (_offset <= -_textWidth)
                _offset += _textWidth;

            Canvas.SetLeft(TextA, _offset);
            Canvas.SetLeft(TextB, _offset + _textWidth);
        }
        else
        {
            _offset += delta;
            if (_offset >= _textWidth)
                _offset -= _textWidth;

            Canvas.SetLeft(TextA, _offset);
            Canvas.SetLeft(TextB, _offset - _textWidth);
        }
    }

    private void ClipHost_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateClip();

    private void UpdateClip()
    {
        double w = Math.Max(0, TickerCanvas.ActualWidth);
        double h = Math.Max(24, TickerCanvas.ActualHeight);
        CanvasClipRect.Rect = new Rect(0, 0, w, h);
    }

    private void ClipHost_PointerEntered(object sender, PointerRoutedEventArgs e) => _isHovering = true;
    private void ClipHost_PointerExited(object sender, PointerRoutedEventArgs e) => _isHovering = false;

    private void ClipHost_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _viewModel?.TogglePause();
    }

    private static bool TryParseHex(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        string clean = hex.Trim().TrimStart('#');
        try
        {
            if (clean.Length == 6)
            {
                color = Color.FromArgb(255,
                    byte.Parse(clean[0..2], NumberStyles.HexNumber),
                    byte.Parse(clean[2..4], NumberStyles.HexNumber),
                    byte.Parse(clean[4..6], NumberStyles.HexNumber));
                return true;
            }
            if (clean.Length == 8)
            {
                color = Color.FromArgb(
                    byte.Parse(clean[0..2], NumberStyles.HexNumber),
                    byte.Parse(clean[2..4], NumberStyles.HexNumber),
                    byte.Parse(clean[4..6], NumberStyles.HexNumber),
                    byte.Parse(clean[6..8], NumberStyles.HexNumber));
                return true;
            }
        }
        catch { }
        return false;
    }
}


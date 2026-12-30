using AuraBar.WinUI.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace AuraBar.WinUI.Views.Controls;

/// <summary>
/// Ícone interativo da Dock estilo macOS com física de mola (spring magnification),
/// animação de bounce ao abrir, indicador de app ativo e menu de contexto.
/// </summary>
public sealed partial class DockIconControl : UserControl
{
    public PinnedApp AppItem { get; }

    private double _currentScale = 1.0;
    private double _targetScale = 1.0;
    private double _scaleVelocity;

    private double _bounceOffset;
    private double _bounceVelocity;
    private bool _isBouncing;

    public event Action<PinnedApp>? LaunchRequested;
    public event Action<PinnedApp>? RemoveRequested;
    public event Action<PinnedApp>? HideToDrawerRequested;
    public event Action? AddRequested;
    public event Action<DockIconControl>? HoverEntered;
    public event Action<DockIconControl>? HoverExited;

    private Color _normalPlateBg = Color.FromArgb(40, 255, 255, 255);
    private Color _hoverPlateBg = Color.FromArgb(88, 255, 255, 255);

    public DockIconControl(
        PinnedApp app,
        ImageSource? iconSource,
        double baseSize,
        Color accentColor,
        IconContainerStyle containerStyle = IconContainerStyle.GlassSquare,
        IconVisualType visualType = IconVisualType.RealColor,
        Color? iconTint = null,
        double cornerRadius = 10,
        double borderThickness = 1.0,
        double backgroundOpacity = 0.16)
    {
        InitializeComponent();
        AppItem = app;

        double clamped = Math.Clamp(baseSize, 22, 48);
        IconPlate.Width = clamped + 4;
        IconPlate.Height = clamped + 4;
        double effectiveRadius = containerStyle == IconContainerStyle.PillSoft
            ? (clamped + 4) / 2.0
            : Math.Clamp(cornerRadius, 0, (clamped + 4) / 2.0);
        IconPlate.CornerRadius = new CornerRadius(Math.Round(effectiveRadius));

        Color tint = iconTint ?? accentColor;
        byte bgAlpha = (byte)Math.Clamp(Math.Round(backgroundOpacity * 255.0), 0, 160);
        double stroke = Math.Clamp(borderThickness, 0.0, 3.0);

        switch (containerStyle)
        {
            case IconContainerStyle.CleanFloating:
                _normalPlateBg = Color.FromArgb(0, 255, 255, 255);
                _hoverPlateBg = Color.FromArgb(48, tint.R, tint.G, tint.B);
                IconPlate.BorderThickness = new Thickness(0);
                IconPlate.BorderBrush = new SolidColorBrush(Color.FromArgb(0, 255, 255, 255));
                break;

            case IconContainerStyle.OutlineOnly:
                _normalPlateBg = Color.FromArgb(0, 255, 255, 255);
                _hoverPlateBg = Color.FromArgb(44, tint.R, tint.G, tint.B);
                IconPlate.BorderThickness = new Thickness(Math.Max(1.0, stroke));
                IconPlate.BorderBrush = new SolidColorBrush(Color.FromArgb(145, tint.R, tint.G, tint.B));
                break;

            case IconContainerStyle.NeonGlowFrame:
                _normalPlateBg = Color.FromArgb((byte)Math.Min(70, (int)bgAlpha), tint.R, tint.G, tint.B);
                _hoverPlateBg = Color.FromArgb(105, tint.R, tint.G, tint.B);
                IconPlate.BorderThickness = new Thickness(Math.Max(1.2, stroke));
                IconPlate.BorderBrush = new SolidColorBrush(Color.FromArgb(215, tint.R, tint.G, tint.B));
                break;

            default: // GlassSquare / PillSoft
                _normalPlateBg = Color.FromArgb(bgAlpha, 255, 255, 255);
                _hoverPlateBg = Color.FromArgb((byte)Math.Min(130, bgAlpha + 48), 255, 255, 255);
                IconPlate.BorderThickness = new Thickness(stroke);
                IconPlate.BorderBrush = new SolidColorBrush(Color.FromArgb(stroke > 0 ? (byte)64 : (byte)0, 255, 255, 255));
                break;
        }
        IconPlate.Background = new SolidColorBrush(_normalPlateBg);

        ToolTipService.SetToolTip(this, $"{app.Name}\n{app.TargetPath}");

        bool useRealBitmap = iconSource != null && visualType == IconVisualType.RealColor;
        if (useRealBitmap)
        {
            AppIconImage.Source = iconSource;
            AppIconImage.Width = clamped * 0.78;
            AppIconImage.Height = clamped * 0.78;
            AppIconImage.Visibility = Visibility.Visible;
            FallbackGlyph.Visibility = Visibility.Collapsed;
        }
        else
        {
            FallbackGlyph.Glyph = string.IsNullOrWhiteSpace(app.IconGlyph) ? "\uE71D" : app.IconGlyph;
            FallbackGlyph.FontSize = Math.Clamp(clamped * 0.52, 13, 24);
            FallbackGlyph.Foreground = new SolidColorBrush(visualType == IconVisualType.DuotoneNeon ? accentColor : tint);
            FallbackGlyph.Visibility = Visibility.Visible;
            AppIconImage.Visibility = Visibility.Collapsed;
        }

        RunningDot.Fill = new SolidColorBrush(tint);

        UpdateRunningIndicator(app.IsRunning);
        app.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PinnedApp.IsRunning))
                DispatcherQueue.TryEnqueue(() => UpdateRunningIndicator(app.IsRunning));
        };
    }

    public void SetTargetScale(double scale) => _targetScale = Math.Clamp(scale, 1.0, 1.9);

    public void TriggerBounce()
    {
        _isBouncing = true;
        _bounceVelocity = -7.5;
    }

    /// <summary>
    /// Avança um passo da física de mola (stiffness + damping) e do bounce de abertura.
    /// </summary>
    public void StepPhysics(double stiffness, double damping, bool liftUpwards)
    {
        double force = (_targetScale - _currentScale) * stiffness;
        _scaleVelocity = (_scaleVelocity + force) * damping;
        _currentScale += _scaleVelocity;

        if (Math.Abs(_targetScale - _currentScale) < 0.002 && Math.Abs(_scaleVelocity) < 0.002)
        {
            _currentScale = _targetScale;
            _scaleVelocity = 0;
        }

        if (_isBouncing)
        {
            _bounceVelocity += 0.65; // gravidade suave
            _bounceOffset += _bounceVelocity;
            if (_bounceOffset >= 0)
            {
                _bounceOffset = 0;
                if (Math.Abs(_bounceVelocity) > 2.2)
                    _bounceVelocity = -_bounceVelocity * 0.48;
                else
                {
                    _bounceVelocity = 0;
                    _isBouncing = false;
                }
            }
        }

        IconTransform.ScaleX = _currentScale;
        IconTransform.ScaleY = _currentScale;

        double liftSign = liftUpwards ? -1.0 : 1.0;
        double magLift = (_currentScale - 1.0) * 10.0 * liftSign;
        IconTransform.TranslateY = magLift + _bounceOffset;
    }

    public void UpdateRunningIndicator(bool running)
    {
        RunningDot.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsLeftButtonPressed)
        {
            LaunchRequested?.Invoke(AppItem);
            e.Handled = true;
        }
    }

    public void SetHoverVisual(bool hovered)
    {
        IconPlate.Background = new SolidColorBrush(hovered ? _hoverPlateBg : _normalPlateBg);
    }

    private void RootGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        HoverEntered?.Invoke(this);
    }

    private void RootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        HoverExited?.Invoke(this);
    }

    private void RootGrid_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        var flyout = new MenuFlyout();

        var openItem = new MenuFlyoutItem { Text = $"Abrir {AppItem.Name}", Icon = new FontIcon { Glyph = "\uE8A7" } };
        openItem.Click += (_, _) => LaunchRequested?.Invoke(AppItem);
        flyout.Items.Add(openItem);

        var hideToDrawerItem = new MenuFlyoutItem { Text = "Ocultar na gaveta de apps", Icon = new FontIcon { Glyph = "\uE71D" } };
        hideToDrawerItem.Click += (_, _) => HideToDrawerRequested?.Invoke(AppItem);
        flyout.Items.Add(hideToDrawerItem);

        var addItem = new MenuFlyoutItem { Text = "Adicionar aplicativo...", Icon = new FontIcon { Glyph = "\uE710" } };
        addItem.Click += (_, _) => AddRequested?.Invoke();
        flyout.Items.Add(addItem);

        var removeItem = new MenuFlyoutItem { Text = "Remover aplicativo", Icon = new FontIcon { Glyph = "\uE74D" } };
        removeItem.Click += (_, _) => RemoveRequested?.Invoke(AppItem);
        flyout.Items.Add(removeItem);

        flyout.ShowAt(this, e.GetPosition(this));
        e.Handled = true;
    }
}


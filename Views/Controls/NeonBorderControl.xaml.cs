using System.Diagnostics;
using System.Numerics;
using AuraBar.WinUI.Core.Models;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace AuraBar.WinUI.Views.Controls;

/// <summary>
/// Motor de Bordas, Contornos &amp; Efeitos de Luz acelerado por GPU via Win2D (Direct2D).
/// Suporta bordas estilo pílula ultra-nítidas, brilho ambiente, fio cristalino interno,
/// cometa orbital, onda dupla superior/inferior, spotlight magnético no cursor e aurora líquida.
/// </summary>
public sealed partial class NeonBorderControl : UserControl
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _phase;
    private float _smoothedHover;
    private float _smoothedAudio;
    private float _pointerX = -1f;
    private float _pointerY = -1f;
    private long _lastPointerInvalidateTicks;
    private bool _isRenderingHooked;
    private Func<float>? _audioSampler;

    public NeonBorderControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public void AttachAudioSampler(Func<float> sampler) => _audioSampler = sampler;

    public void SetPointerPosition(double x, double y, bool active)
    {
        float nx = active ? (float)x : -1f;
        float ny = active ? (float)y : -1f;
        if (MathF.Abs(nx - _pointerX) < 1.5f && MathF.Abs(ny - _pointerY) < 1.5f && active)
            return;

        _pointerX = nx;
        _pointerY = ny;

        if (!_isRenderingHooked && (EnableMouseSpotlight || AnimationMode == NeonAnimationMode.MouseSpotlight))
        {
            long now = Stopwatch.GetTimestamp();
            long minStep = Stopwatch.Frequency / 60; // Limita redraws de mouse a 60Hz quando em repouso
            if (!active || now - _lastPointerInvalidateTicks >= minStep)
            {
                _lastPointerInvalidateTicks = now;
                NeonCanvas?.Invalidate();
            }
        }
    }

    #region Dependency Properties

    public static readonly DependencyProperty PrimaryColorProperty =
        DependencyProperty.Register(nameof(PrimaryColor), typeof(Color), typeof(NeonBorderControl),
            new PropertyMetadata(Color.FromArgb(255, 139, 116, 184), OnVisualPropertyChanged));

    public static readonly DependencyProperty SecondaryColorProperty =
        DependencyProperty.Register(nameof(SecondaryColor), typeof(Color), typeof(NeonBorderControl),
            new PropertyMetadata(Color.FromArgb(255, 111, 90, 158), OnVisualPropertyChanged));

    public static readonly DependencyProperty TertiaryColorProperty =
        DependencyProperty.Register(nameof(TertiaryColor), typeof(Color), typeof(NeonBorderControl),
            new PropertyMetadata(Color.FromArgb(255, 157, 132, 204), OnVisualPropertyChanged));

    public static readonly DependencyProperty BorderThicknessValueProperty =
        DependencyProperty.Register(nameof(BorderThicknessValue), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(1.5, OnVisualPropertyChanged));

    public static readonly DependencyProperty BorderOpacityProperty =
        DependencyProperty.Register(nameof(BorderOpacity), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(0.86, OnVisualPropertyChanged));

    public static readonly DependencyProperty CornerRadiusValueProperty =
        DependencyProperty.Register(nameof(CornerRadiusValue), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(22.0, OnVisualPropertyChanged));

    public static readonly DependencyProperty AnimationModeProperty =
        DependencyProperty.Register(nameof(AnimationMode), typeof(NeonAnimationMode), typeof(NeonBorderControl),
            new PropertyMetadata(NeonAnimationMode.StaticGlow, OnAnimationModeChanged));

    public static readonly DependencyProperty AnimationSpeedProperty =
        DependencyProperty.Register(nameof(AnimationSpeed), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(1.0, OnVisualPropertyChanged));

    public static readonly DependencyProperty GlowIntensityProperty =
        DependencyProperty.Register(nameof(GlowIntensity), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(0.45, OnVisualPropertyChanged));

    public static readonly DependencyProperty GlowSpreadProperty =
        DependencyProperty.Register(nameof(GlowSpread), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(1.25, OnVisualPropertyChanged));

    public static readonly DependencyProperty InnerRimOpacityProperty =
        DependencyProperty.Register(nameof(InnerRimOpacity), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(0.42, OnVisualPropertyChanged));

    public static readonly DependencyProperty ShowOuterShadowProperty =
        DependencyProperty.Register(nameof(ShowOuterShadow), typeof(bool), typeof(NeonBorderControl),
            new PropertyMetadata(true, OnVisualPropertyChanged));

    public static readonly DependencyProperty ShadowOpacityProperty =
        DependencyProperty.Register(nameof(ShadowOpacity), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(0.45, OnVisualPropertyChanged));

    public static readonly DependencyProperty EnableMouseSpotlightProperty =
        DependencyProperty.Register(nameof(EnableMouseSpotlight), typeof(bool), typeof(NeonBorderControl),
            new PropertyMetadata(true, OnVisualPropertyChanged));

    public static readonly DependencyProperty EnableAmbientAuroraProperty =
        DependencyProperty.Register(nameof(EnableAmbientAurora), typeof(bool), typeof(NeonBorderControl),
            new PropertyMetadata(false, OnAnimationModeChanged));

    public static readonly DependencyProperty AmbientAuroraOpacityProperty =
        DependencyProperty.Register(nameof(AmbientAuroraOpacity), typeof(double), typeof(NeonBorderControl),
            new PropertyMetadata(0.18, OnVisualPropertyChanged));

    public static readonly DependencyProperty BorderStyleProperty =
        DependencyProperty.Register(nameof(BorderStyle), typeof(BarBorderStyle), typeof(NeonBorderControl),
            new PropertyMetadata(BarBorderStyle.PillGlassRim, OnVisualPropertyChanged));

    public static readonly DependencyProperty IsHoveredProperty =
        DependencyProperty.Register(nameof(IsHovered), typeof(bool), typeof(NeonBorderControl),
            new PropertyMetadata(false, OnVisualPropertyChanged));

    public BarBorderStyle BorderStyle { get => (BarBorderStyle)GetValue(BorderStyleProperty); set => SetValue(BorderStyleProperty, value); }
    public Color PrimaryColor { get => (Color)GetValue(PrimaryColorProperty); set => SetValue(PrimaryColorProperty, value); }
    public Color SecondaryColor { get => (Color)GetValue(SecondaryColorProperty); set => SetValue(SecondaryColorProperty, value); }
    public Color TertiaryColor { get => (Color)GetValue(TertiaryColorProperty); set => SetValue(TertiaryColorProperty, value); }
    public double BorderThicknessValue { get => (double)GetValue(BorderThicknessValueProperty); set => SetValue(BorderThicknessValueProperty, value); }
    public double BorderOpacity { get => (double)GetValue(BorderOpacityProperty); set => SetValue(BorderOpacityProperty, value); }
    public double CornerRadiusValue { get => (double)GetValue(CornerRadiusValueProperty); set => SetValue(CornerRadiusValueProperty, value); }
    public NeonAnimationMode AnimationMode { get => (NeonAnimationMode)GetValue(AnimationModeProperty); set => SetValue(AnimationModeProperty, value); }
    public double AnimationSpeed { get => (double)GetValue(AnimationSpeedProperty); set => SetValue(AnimationSpeedProperty, value); }
    public double GlowIntensity { get => (double)GetValue(GlowIntensityProperty); set => SetValue(GlowIntensityProperty, value); }
    public double GlowSpread { get => (double)GetValue(GlowSpreadProperty); set => SetValue(GlowSpreadProperty, value); }
    public double InnerRimOpacity { get => (double)GetValue(InnerRimOpacityProperty); set => SetValue(InnerRimOpacityProperty, value); }
    public bool ShowOuterShadow { get => (bool)GetValue(ShowOuterShadowProperty); set => SetValue(ShowOuterShadowProperty, value); }
    public double ShadowOpacity { get => (double)GetValue(ShadowOpacityProperty); set => SetValue(ShadowOpacityProperty, value); }
    public bool EnableMouseSpotlight { get => (bool)GetValue(EnableMouseSpotlightProperty); set => SetValue(EnableMouseSpotlightProperty, value); }
    public bool EnableAmbientAurora { get => (bool)GetValue(EnableAmbientAuroraProperty); set => SetValue(EnableAmbientAuroraProperty, value); }
    public double AmbientAuroraOpacity { get => (double)GetValue(AmbientAuroraOpacityProperty); set => SetValue(AmbientAuroraOpacityProperty, value); }
    public bool IsHovered { get => (bool)GetValue(IsHoveredProperty); set => SetValue(IsHoveredProperty, value); }

    private static void OnVisualPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is NeonBorderControl ctrl)
            ctrl.NeonCanvas?.Invalidate();
    }

    private static void OnAnimationModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is NeonBorderControl ctrl)
        {
            ctrl.UpdateRenderLoopSubscription();
            ctrl.NeonCanvas?.Invalidate();
        }
    }

    #endregion

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateRenderLoopSubscription();
        NeonCanvas.Invalidate();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UnhookRenderLoop();
        NeonCanvas.RemoveFromVisualTree();
    }

    private void UpdateRenderLoopSubscription()
    {
        bool needsLoop = EnableAmbientAurora || AnimationMode is NeonAnimationMode.ChromaFlow
            or NeonAnimationMode.Breathing
            or NeonAnimationMode.AudioReactive
            or NeonAnimationMode.HoverReactive
            or NeonAnimationMode.CometOrbit
            or NeonAnimationMode.DualWave
            or NeonAnimationMode.MouseSpotlight;

        if (needsLoop && IsLoaded)
        {
            if (!_isRenderingHooked)
            {
                _clock.Restart();
                CompositionTarget.Rendering += OnCompositionRendering;
                _isRenderingHooked = true;
            }
        }
        else
        {
            UnhookRenderLoop();
        }
    }

    private void UnhookRenderLoop()
    {
        if (_isRenderingHooked)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _isRenderingHooked = false;
        }
    }

    private void OnCompositionRendering(object? sender, object e)
    {
        double dt = Math.Clamp(_clock.Elapsed.TotalSeconds, 0.001, 0.1);
        _clock.Restart();

        _phase = (_phase + dt * Math.Clamp(AnimationSpeed, 0.2, 4.0)) % (Math.PI * 200);

        float targetHover = IsHovered ? 1f : 0f;
        _smoothedHover += (targetHover - _smoothedHover) * (float)Math.Clamp(dt * 10.0, 0.05, 0.35);

        if (AnimationMode == NeonAnimationMode.AudioReactive && _audioSampler != null)
        {
            float rawPeak = _audioSampler();
            float lerpFactor = rawPeak > _smoothedAudio ? 0.45f : 0.12f;
            _smoothedAudio += (rawPeak - _smoothedAudio) * lerpFactor;
        }
        else
        {
            _smoothedAudio *= 0.9f;
        }

        NeonCanvas.Invalidate();
    }

    private void NeonCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        float w = (float)sender.ActualWidth;
        float h = (float)sender.ActualHeight;
        if (w < 8 || h < 8) return;

        var ds = args.DrawingSession;
        float baseOpacity = (float)Math.Clamp(BorderOpacity, 0.0, 1.0);
        float strokeW = (float)Math.Clamp(BorderThicknessValue, 0.5, 6.0);
        float intensity = (float)Math.Clamp(GlowIntensity, 0.0, 1.5);
        float spread = (float)Math.Clamp(GlowSpread, 0.5, 3.0);
        float innerRimAlpha = (float)Math.Clamp(InnerRimOpacity, 0.0, 1.0);

        // Encaixe geométrico exato sobre a pílula GlassSurface (Margin=3) sem sobras ou cortes
        float inset = MathF.Max(2.6f, strokeW * 0.5f + 2.0f);
        var rect = new Rect(inset, inset, Math.Max(1, w - inset * 2), Math.Max(1, h - inset * 2));
        float maxPillRadius = MathF.Min((float)rect.Width, (float)rect.Height) * 0.5f;
        float innerRadius = MathF.Min((float)Math.Clamp(CornerRadiusValue, 0.0, 64.0), maxPillRadius);

        // 0. Aurora líquida interna opcional (fundo sutil animado)
        if (EnableAmbientAurora && AmbientAuroraOpacity > 0.01)
        {
            float aOp = (float)Math.Clamp(AmbientAuroraOpacity, 0.0, 0.5);
            float cx1 = w * (0.28f + 0.18f * MathF.Sin((float)_phase * 0.9f));
            float cx2 = w * (0.72f + 0.18f * MathF.Cos((float)_phase * 0.75f));
            using var clipLayer = ds.CreateLayer(1f, CanvasGeometry.CreateRoundedRectangle(sender, rect, innerRadius, innerRadius));
            using var b1 = new CanvasRadialGradientBrush(sender, WithAlpha(PrimaryColor, (byte)(aOp * 165)), WithAlpha(PrimaryColor, 0))
            {
                Center = new Vector2(cx1, h * 0.45f),
                RadiusX = MathF.Max(w * 0.32f, 90f),
                RadiusY = h * 1.15f
            };
            using var b2 = new CanvasRadialGradientBrush(sender, WithAlpha(TertiaryColor, (byte)(aOp * 155)), WithAlpha(TertiaryColor, 0))
            {
                Center = new Vector2(cx2, h * 0.55f),
                RadiusX = MathF.Max(w * 0.30f, 90f),
                RadiusY = h * 1.15f
            };
            ds.FillRectangle(rect, b1);
            ds.FillRectangle(rect, b2);
        }

        if (baseOpacity <= 0.01f || BorderStyle == BarBorderStyle.None)
            return;

        float dynamicGlow = AnimationMode switch
        {
            NeonAnimationMode.None => 0f,
            NeonAnimationMode.StaticGlow => intensity,
            NeonAnimationMode.ChromaFlow => intensity * (0.85f + 0.15f * _smoothedHover),
            NeonAnimationMode.Breathing => intensity * (0.30f + 0.70f * (float)(0.5 + 0.5 * Math.Sin(_phase * 2.2))),
            NeonAnimationMode.AudioReactive => intensity * (0.28f + 1.35f * _smoothedAudio),
            NeonAnimationMode.HoverReactive => intensity * (0.18f + 1.05f * _smoothedHover),
            NeonAnimationMode.CometOrbit => intensity * 0.75f,
            NeonAnimationMode.DualWave => intensity * 0.85f,
            NeonAnimationMode.MouseSpotlight => intensity * (0.25f + 0.95f * _smoothedHover),
            _ => intensity
        };

        float dynamicOpacity = AnimationMode switch
        {
            NeonAnimationMode.Breathing => baseOpacity * (0.55f + 0.45f * (float)(0.5 + 0.5 * Math.Sin(_phase * 2.2))),
            NeonAnimationMode.HoverReactive => baseOpacity * (0.38f + 0.62f * _smoothedHover),
            NeonAnimationMode.AudioReactive => Math.Clamp(baseOpacity * (0.55f + 0.75f * _smoothedAudio), 0f, 1f),
            _ => baseOpacity
        };

        // 1. Sombra/Aura externa suave abaixo da borda (realça a pílula no papel de parede)
        if (ShowOuterShadow && ShadowOpacity > 0.01)
        {
            byte shadowAlpha = (byte)Math.Clamp(ShadowOpacity * 210.0, 0, 220);
            var shadowRect = new Rect(inset - 0.6f, inset + 0.8f, Math.Max(1, w - (inset - 0.6f) * 2), Math.Max(1, h - (inset - 0.4f) * 2));
            ds.DrawRoundedRectangle(shadowRect, innerRadius + 0.5f, innerRadius + 0.5f,
                Color.FromArgb(shadowAlpha, 6, 4, 14), strokeW + 2.4f);
        }

        // Cria o pincel gradiente principal da borda
        float angle = AnimationMode is NeonAnimationMode.ChromaFlow or NeonAnimationMode.AudioReactive
            ? (float)(_phase * 1.35)
            : 0.25f;

        Vector2 center = new(w * 0.5f, h * 0.5f);
        float halfDiag = MathF.Sqrt(w * w + h * h) * 0.5f;
        Vector2 dir = new(MathF.Cos(angle) * halfDiag, MathF.Sin(angle) * halfDiag);

        var stops = new[]
        {
            new CanvasGradientStop { Position = 0.00f, Color = PrimaryColor },
            new CanvasGradientStop { Position = 0.35f, Color = SecondaryColor },
            new CanvasGradientStop { Position = 0.70f, Color = TertiaryColor },
            new CanvasGradientStop { Position = 1.00f, Color = PrimaryColor }
        };

        using var brush = new CanvasLinearGradientBrush(sender, stops)
        {
            StartPoint = center - dir,
            EndPoint = center + dir,
            Opacity = dynamicOpacity
        };

        using var strokeStyle = new CanvasStrokeStyle
        {
            DashStyle = BorderStyle switch
            {
                BarBorderStyle.Dashed => CanvasDashStyle.Dash,
                BarBorderStyle.Dotted => CanvasDashStyle.Dot,
                _ => CanvasDashStyle.Solid
            },
            DashCap = CanvasCapStyle.Round
        };

        // Estilos especiais de borda (Apenas Topo/Base ou Destaque Inferior — exatamente onde foi marcado em vermelho)
        if (BorderStyle is BarBorderStyle.TopBottomRim or BarBorderStyle.BottomAccent)
        {
            float padX = MathF.Max(innerRadius * 0.65f, 14f);
            float yTop = inset + 0.4f;
            float yBot = h - inset - 0.4f;

            using var horizBrush = new CanvasLinearGradientBrush(sender, new[]
            {
                new CanvasGradientStop { Position = 0.00f, Color = WithAlpha(PrimaryColor, 0) },
                new CanvasGradientStop { Position = 0.14f, Color = PrimaryColor },
                new CanvasGradientStop { Position = 0.50f, Color = TertiaryColor },
                new CanvasGradientStop { Position = 0.86f, Color = SecondaryColor },
                new CanvasGradientStop { Position = 1.00f, Color = WithAlpha(SecondaryColor, 0) }
            })
            {
                StartPoint = new Vector2(padX * 0.3f, 0),
                EndPoint = new Vector2(w - padX * 0.3f, 0),
                Opacity = dynamicOpacity
            };

            // Contorno base bem sutil na pílula inteira para manter a silhueta definida
            brush.Opacity = dynamicOpacity * 0.34f;
            ds.DrawRoundedRectangle(rect, innerRadius, innerRadius, brush, MathF.Max(0.85f, strokeW * 0.65f));

            // Halo + linha brilhante na borda inferior (e superior se TopBottomRim)
            if (dynamicGlow > 0.02f)
            {
                horizBrush.Opacity = Math.Clamp(dynamicOpacity * 0.36f * dynamicGlow, 0f, 1f);
                ds.DrawLine(new Vector2(padX, yBot), new Vector2(w - padX, yBot), horizBrush, strokeW * 3.4f * spread);
                if (BorderStyle == BarBorderStyle.TopBottomRim)
                    ds.DrawLine(new Vector2(padX, yTop), new Vector2(w - padX, yTop), horizBrush, strokeW * 2.6f * spread);
            }

            horizBrush.Opacity = dynamicOpacity;
            ds.DrawLine(new Vector2(padX, yBot), new Vector2(w - padX, yBot), horizBrush, strokeW * 1.15f);
            if (BorderStyle == BarBorderStyle.TopBottomRim)
                ds.DrawLine(new Vector2(padX, yTop), new Vector2(w - padX, yTop), horizBrush, strokeW * 0.95f);
        }
        else
        {
            // 2. Halo Neon multi-pass com controle de spread
            if (dynamicGlow > 0.02f)
            {
                float[] widthMultipliers = [4.6f * spread, 2.8f * spread, 1.75f * spread];
                float[] alphaMultipliers = [0.09f, 0.18f, 0.34f];

                for (int i = 0; i < widthMultipliers.Length; i++)
                {
                    brush.Opacity = Math.Clamp(dynamicOpacity * alphaMultipliers[i] * dynamicGlow, 0f, 1f);
                    float passW = MathF.Min(widthMultipliers[i] * strokeW, 12f);
                    float passInset = MathF.Max(inset, passW * 0.35f);
                    var passRect = new Rect(passInset, passInset, Math.Max(1, w - passInset * 2), Math.Max(1, h - passInset * 2));
                    float passR = MathF.Min(innerRadius, MathF.Min((float)passRect.Width, (float)passRect.Height) * 0.5f);
                    ds.DrawRoundedRectangle(passRect, passR, passR, brush, passW, strokeStyle);
                }
            }

            // 3. Núcleo nítido da borda luminosa
            brush.Opacity = dynamicOpacity;
            ds.DrawRoundedRectangle(rect, innerRadius, innerRadius, brush, strokeW, strokeStyle);

            // 3b. Contorno duplo extra (DoubleGlow)
            if (BorderStyle == BarBorderStyle.DoubleGlow)
            {
                float dInset = inset + strokeW + 2.0f;
                var doubleRect = new Rect(dInset, dInset, Math.Max(1, w - dInset * 2), Math.Max(1, h - dInset * 2));
                float dR = MathF.Max(0, MathF.Min(innerRadius - 2f, MathF.Min((float)doubleRect.Width, (float)doubleRect.Height) * 0.5f));
                brush.Opacity = dynamicOpacity * 0.68f;
                ds.DrawRoundedRectangle(doubleRect, dR, dR, brush, MathF.Max(0.9f, strokeW * 0.58f));
            }
        }

        // 4. Animações especiais de luz percorrendo a borda (CometOrbit / DualWave)
        if (AnimationMode == NeonAnimationMode.CometOrbit)
        {
            float t = (float)((_phase * 0.38) % 1.0);
            Vector2 cometPos = PointOnPillPerimeter(rect, t);
            using var cometBrush = new CanvasRadialGradientBrush(sender, new[]
            {
                new CanvasGradientStop { Position = 0.0f, Color = Color.FromArgb(255, 255, 255, 255) },
                new CanvasGradientStop { Position = 0.32f, Color = WithAlpha(PrimaryColor, 235) },
                new CanvasGradientStop { Position = 0.72f, Color = WithAlpha(TertiaryColor, 95) },
                new CanvasGradientStop { Position = 1.0f, Color = WithAlpha(TertiaryColor, 0) }
            })
            {
                Center = cometPos,
                RadiusX = 76f * spread,
                RadiusY = 30f * spread
            };
            ds.DrawRoundedRectangle(rect, innerRadius, innerRadius, cometBrush, strokeW + 2.2f);
        }
        else if (AnimationMode == NeonAnimationMode.DualWave)
        {
            float x1 = w * (0.5f + 0.45f * MathF.Sin((float)_phase * 1.4f));
            float x2 = w * (0.5f - 0.45f * MathF.Sin((float)_phase * 1.4f));
            using var wave1 = new CanvasRadialGradientBrush(sender, WithAlpha(PrimaryColor, 240), WithAlpha(PrimaryColor, 0))
            {
                Center = new Vector2(x1, inset),
                RadiusX = MathF.Max(90f, w * 0.16f) * spread,
                RadiusY = 26f
            };
            using var wave2 = new CanvasRadialGradientBrush(sender, WithAlpha(TertiaryColor, 240), WithAlpha(TertiaryColor, 0))
            {
                Center = new Vector2(x2, h - inset),
                RadiusX = MathF.Max(90f, w * 0.16f) * spread,
                RadiusY = 26f
            };
            ds.DrawRoundedRectangle(rect, innerRadius, innerRadius, wave1, strokeW + 2.0f);
            ds.DrawRoundedRectangle(rect, innerRadius, innerRadius, wave2, strokeW + 2.0f);
        }

        // 5. Spotlight magnético na borda acompanhando o mouse
        if ((EnableMouseSpotlight || AnimationMode == NeonAnimationMode.MouseSpotlight) && _pointerX >= 0 && _pointerY >= 0)
        {
            float spotAlpha = AnimationMode == NeonAnimationMode.MouseSpotlight ? 0.95f : 0.65f;
            using var spotBrush = new CanvasRadialGradientBrush(sender, new[]
            {
                new CanvasGradientStop { Position = 0.0f, Color = WithAlpha(Color.FromArgb(255, 255, 255, 255), (byte)(spotAlpha * 210)) },
                new CanvasGradientStop { Position = 0.38f, Color = WithAlpha(TertiaryColor, (byte)(spotAlpha * 190)) },
                new CanvasGradientStop { Position = 1.0f, Color = WithAlpha(PrimaryColor, 0) }
            })
            {
                Center = new Vector2(_pointerX, _pointerY),
                RadiusX = 96f * spread,
                RadiusY = 48f * spread
            };
            ds.DrawRoundedRectangle(rect, innerRadius, innerRadius, spotBrush, strokeW + 1.4f);
        }

        // 6. Fio interno especular estilo Liquid Glass / PillGlassRim (realça muito a qualidade da borda)
        float effectiveRim = BorderStyle == BarBorderStyle.PillGlassRim
            ? MathF.Max(innerRimAlpha, 0.45f)
            : innerRimAlpha;
        if (effectiveRim > 0.02f)
        {
            using var rimBrush = new CanvasLinearGradientBrush(sender, new[]
            {
                new CanvasGradientStop { Position = 0.0f, Color = Color.FromArgb((byte)(effectiveRim * 130), 255, 255, 255) },
                new CanvasGradientStop { Position = 0.5f, Color = Color.FromArgb((byte)(effectiveRim * 40), 235, 225, 255) },
                new CanvasGradientStop { Position = 1.0f, Color = Color.FromArgb((byte)(effectiveRim * 90), 220, 200, 255) }
            })
            {
                StartPoint = new Vector2(0, inset),
                EndPoint = new Vector2(0, h - inset)
            };
            float rimIn = inset + MathF.Max(0.8f, strokeW * 0.6f);
            var rimRect = new Rect(rimIn, rimIn, Math.Max(1, w - rimIn * 2), Math.Max(1, h - rimIn * 2));
            float rimR = MathF.Max(0, MathF.Min(innerRadius - 0.8f, MathF.Min((float)rimRect.Width, (float)rimRect.Height) * 0.5f));
            ds.DrawRoundedRectangle(rimRect, rimR, rimR, rimBrush, 0.85f);
        }
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static Vector2 PointOnPillPerimeter(Rect r, float t)
    {
        float x0 = (float)r.X, y0 = (float)r.Y, w = (float)r.Width, h = (float)r.Height;
        float perim = 2f * (w + h);
        float d = (t % 1f) * perim;
        if (d < w) return new Vector2(x0 + d, y0);
        d -= w;
        if (d < h) return new Vector2(x0 + w, y0 + d);
        d -= h;
        if (d < w) return new Vector2(x0 + w - d, y0 + h);
        d -= w;
        return new Vector2(x0, y0 + h - d);
    }
}

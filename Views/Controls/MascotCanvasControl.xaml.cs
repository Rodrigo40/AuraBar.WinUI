using System.Numerics;
using AuraBar.WinUI.Core.Models;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace AuraBar.WinUI.Views.Controls;

/// <summary>
/// Controle reutilizável Win2D (60 FPS) do Robô Vivo da RRZC BAR — usado tanto na bolha minimizada
/// quanto na pré-visualização ao vivo da janela de Configurações.
/// Suporta 6 estilos de rosto, cores customizadas, animações de repouso, rastreamento 2.5D do mouse
/// e reações visuais distintas (pulo feliz, piscadela, curioso, copiando/carregando, celebração, giro).
/// </summary>
public sealed partial class MascotCanvasControl : UserControl
{
    private readonly Random _rng = new();
    private bool _running;

    // Aparência configurável
    public MascotFaceStyle FaceStyle { get; set; } = MascotFaceStyle.CyberBuddy;
    public MascotAnimationStyle IdleAnimation { get; set; } = MascotAnimationStyle.Breathing;
    public bool FollowMouse { get; set; } = true;
    public bool BlinkEnabled { get; set; } = true;
    public bool NeonRingEnabled { get; set; } = true;
    public double GlowIntensity { get; set; } = 1.0;
    public double GlassSheenOpacity { get; set; } = 0.35;
    public double RingThickness { get; set; } = 2.6;
    public double RingOpacity { get; set; } = 1.0;
    public double InnerRimOpacity { get; set; } = 0.45;
    public bool ShadowEnabled { get; set; } = true;
    public double ShadowOpacity { get; set; } = 0.55;
    public double ShadowSpread { get; set; } = 1.0;
    public bool IsHovered { get; set; }

    public Color BodyColor { get; set; } = Color.FromArgb(255, 226, 232, 240);
    public Color VisorColor { get; set; } = Color.FromArgb(255, 15, 23, 42);
    public Color EyeColor { get; set; } = Color.FromArgb(255, 0, 229, 255);
    public Color AccentColor { get; set; } = Color.FromArgb(255, 168, 85, 247);
    public Color CheekColor { get; set; } = Color.FromArgb(255, 236, 72, 153);

    // Alvo normalizado de olhar (-1..1), atualizado externamente pela janela dona
    public float TargetLookX { get; set; }
    public float TargetLookY { get; set; }

    // Estado contínuo de cópia de arquivos e música do sistema
    public bool IsWorkingLoop { get; set; }
    public bool ReactToMusic { get; set; } = true;
    public MascotMusicMotionStyle MusicMotionStyle { get; set; } = MascotMusicMotionStyle.FullDance;
    public MascotMusicEffectStyle MusicEffectStyle { get; set; } = MascotMusicEffectStyle.AllEffects;
    public double MusicSensitivity { get; set; } = 1.4;
    public bool MusicHeadphonesEnabled { get; set; } = true;
    public bool IsMusicActive { get; set; }
    public float MusicAudioLevel { get; set; }

    // Estado de Timer / Cronômetro animado no Robô
    public bool TimerActive { get; set; }
    public string TimerDisplayText { get; set; } = string.Empty;
    public double TimerProgress { get; set; }
    public bool TimerIsFinalCountdown { get; set; }

    private string _lastTimerText = string.Empty;
    private float _timerDigitPulse;
    private float _smoothedMusicLevel;
    private float _musicDemoTimer;

    // Física e estados de animação
    private double _elapsed;
    private float _headYaw;
    private float _headPitch;
    private float _headRoll;
    private float _eyeX;
    private float _eyeY;

    private float _blinkAmount;
    private double _nextBlinkTime = 2.6;
    private double _blinkPhase = -1;
    private bool _doubleBlinkPending;

    private float _bounceY;
    private float _bounceVel;
    private float _talkEnergy;
    private float _soundWavePhase;

    private MascotReactionAction _activeReaction = MascotReactionAction.None;
    private float _reactionTimer;

    public MascotCanvasControl()
    {
        InitializeComponent();
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => Stop();
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        CompositionTarget.Rendering += OnFrame;
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    public void TriggerMusicPreview(float durationSec = 4.0f)
    {
        _musicDemoTimer = Math.Max(_musicDemoTimer, durationSec);
    }

    public void TriggerReaction(MascotReactionAction action, float durationSec = 1.25f)
    {
        if (action == MascotReactionAction.None) return;

        _activeReaction = action;
        _reactionTimer = Math.Max(_reactionTimer, durationSec);
        _talkEnergy = 1.0f;
        _soundWavePhase = 0.01f;

        switch (action)
        {
            case MascotReactionAction.HappyJump:
                _bounceVel = -6.5f;
                break;
            case MascotReactionAction.Celebrate:
            case MascotReactionAction.HeartBurst:
                _bounceVel = -7.8f;
                break;
            case MascotReactionAction.MusicVibe:
                _bounceVel = -5.5f;
                _musicDemoTimer = Math.Max(_musicDemoTimer, 2.2f);
                break;
            case MascotReactionAction.WinkChirp:
                _bounceVel = -4.2f;
                break;
            case MascotReactionAction.CuriousPeek:
                _bounceVel = -3.0f;
                break;
            case MascotReactionAction.SpinHead:
                _bounceVel = -5.0f;
                break;
        }
    }

    private void OnFrame(object? sender, object e)
    {
        if (!_running) return;
        StepAnimation(1f / 60f);
        MascotCanvas?.Invalidate();
    }

    public void StepAnimation(float dt = 1f / 60f)
    {
        _elapsed += dt;

        float lookX = FollowMouse ? Math.Clamp(TargetLookX, -1f, 1f) : 0f;
        float lookY = FollowMouse ? Math.Clamp(TargetLookY, -1f, 1f) : 0f;

        if (_activeReaction == MascotReactionAction.CuriousPeek && _reactionTimer > 0)
        {
            // Inclina a cabeça com curiosidade
            lookX = Math.Clamp(lookX + 0.35f, -1f, 1f);
        }

        _headYaw += (lookX - _headYaw) * 0.14f;
        _headPitch += (lookY - _headPitch) * 0.14f;

        // Música real ou demonstração de teste
        if (_musicDemoTimer > 0) _musicDemoTimer = Math.Max(0, _musicDemoTimer - dt);
        bool musicOn = ReactToMusic && (IsMusicActive || _musicDemoTimer > 0);
        float rawAudio = _musicDemoTimer > 0
            ? (float)(0.42 + 0.45 * Math.Pow(Math.Max(0, Math.Sin(_elapsed * 7.8)), 2.0))
            : (IsMusicActive ? Math.Clamp(MusicAudioLevel * (float)Math.Clamp(MusicSensitivity, 0.5, 3.0), 0.08f, 1.0f) : 0f);
        float targetAudio = musicOn ? rawAudio : 0f;
        _smoothedMusicLevel += (targetAudio - _smoothedMusicLevel) * (targetAudio > _smoothedMusicLevel ? 0.38f : 0.14f);

        float targetRoll = lookX * 13.5f * (1f - Math.Abs(lookY) * 0.25f);
        if (_activeReaction == MascotReactionAction.CuriousPeek && _reactionTimer > 0)
            targetRoll += 16f;
        else if (_activeReaction == MascotReactionAction.SpinHead && _reactionTimer > 0)
            targetRoll += MathF.Sin((float)_elapsed * 18f) * 28f;
        else if (musicOn && MusicMotionStyle != MascotMusicMotionStyle.None)
        {
            float beatBoost = 0.45f + _smoothedMusicLevel * 1.15f;
            targetRoll += MusicMotionStyle switch
            {
                MascotMusicMotionStyle.FullDance => MathF.Sin((float)_elapsed * 6.5f) * 14f * beatBoost,
                MascotMusicMotionStyle.GrooveSway => MathF.Sin((float)_elapsed * 4.4f) * 12f * beatBoost,
                MascotMusicMotionStyle.HypnoticSpin => MathF.Sin((float)_elapsed * 9.0f) * 22f * beatBoost,
                MascotMusicMotionStyle.HeadBob => MathF.Sin((float)_elapsed * 5.0f) * 5f * beatBoost,
                _ => 0f
            };
        }
        else if (IdleAnimation == MascotAnimationStyle.Energetic)
            targetRoll += MathF.Sin((float)_elapsed * 4.5f) * 4.5f;
        else if (IdleAnimation == MascotAnimationStyle.DiscoBounce)
            targetRoll += MathF.Sin((float)_elapsed * 5.2f) * 9.0f;
        else if (IdleAnimation == MascotAnimationStyle.OrbitTilt)
            targetRoll += MathF.Sin((float)_elapsed * 2.2f) * 11.0f;

        _headRoll += (targetRoll - _headRoll) * 0.14f;

        _eyeX += (lookX - _eyeX) * 0.28f;
        _eyeY += (lookY - _eyeY) * 0.28f;

        // Piscar natural
        if (BlinkEnabled)
        {
            if (_blinkPhase < 0 && _elapsed >= _nextBlinkTime)
            {
                _blinkPhase = 0;
                _doubleBlinkPending = _rng.NextDouble() < 0.24;
            }

            if (_blinkPhase >= 0)
            {
                _blinkPhase += dt * 7.5;
                if (_blinkPhase >= Math.PI)
                {
                    _blinkAmount = 0;
                    if (_doubleBlinkPending)
                    {
                        _doubleBlinkPending = false;
                        _blinkPhase = 0;
                    }
                    else
                    {
                        _blinkPhase = -1;
                        _nextBlinkTime = _elapsed + 2.4 + _rng.NextDouble() * 3.0;
                    }
                }
                else
                {
                    _blinkAmount = (float)Math.Sin(_blinkPhase);
                }
            }
        }
        else
        {
            _blinkAmount = 0;
        }

        // Física do bounce
        if (_bounceY < 0 || _bounceVel != 0)
        {
            _bounceVel += 0.56f;
            _bounceY += _bounceVel;
            if (_bounceY > 0)
            {
                _bounceY = 0;
                if (Math.Abs(_bounceVel) > 1.8f)
                    _bounceVel = -_bounceVel * 0.42f;
                else
                    _bounceVel = 0;
            }
        }

        if (_reactionTimer > 0)
        {
            _reactionTimer = Math.Max(0, _reactionTimer - dt);
            if (_reactionTimer <= 0)
                _activeReaction = MascotReactionAction.None;
        }

        if (_talkEnergy > 0) _talkEnergy = Math.Max(0, _talkEnergy - dt * 2.0f);
        if (_timerDigitPulse > 0) _timerDigitPulse = Math.Max(0, _timerDigitPulse - dt * 3.8f);
        if (TimerActive && !string.Equals(_lastTimerText, TimerDisplayText, StringComparison.Ordinal))
        {
            _lastTimerText = TimerDisplayText;
            _timerDigitPulse = 1.0f;
            if (TimerIsFinalCountdown)
                _bounceVel = -3.8f;
        }
        if (_soundWavePhase > 0)
        {
            _soundWavePhase += dt * 2.3f;
            if (_soundWavePhase >= 1f) _soundWavePhase = 0;
        }
    }

    private void MascotCanvas_Draw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        DrawScene(args.DrawingSession, sender, (float)sender.ActualWidth, (float)sender.ActualHeight, outerPadding: 9f);
    }

    /// <summary>
    /// Renderiza o Robô Vivo em qualquer DrawingSession Win2D (tanto no preview XAML quanto em CanvasRenderTarget 2× Supersampled com alfa por pixel).
    /// </summary>
    public void DrawScene(CanvasDrawingSession ds, Microsoft.Graphics.Canvas.ICanvasResourceCreator sender, float w, float h, float outerPadding = 0f)
    {
        ds.Antialiasing = CanvasAntialiasing.Antialiased;
        ds.TextAntialiasing = Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing.Grayscale;

        if (w < 24 || h < 24) return;

        float cx = w * 0.5f;
        float cy = h * 0.5f;
        float radius = Math.Max(12f, Math.Min(w, h) * 0.5f - outerPadding);
        float scale = radius / 62f; // Normalizado para diâmetro base 124

        // 0. Sombra ambiente circular suave + halo néon externo com alfa suave (100% ajustável nas definições!)
        float glowMul = (float)Math.Clamp(GlowIntensity, 0.0, 2.0);
        float shOp = (float)Math.Clamp(ShadowOpacity, 0.0, 1.0);
        float shSpread = (float)Math.Clamp(ShadowSpread, 0.4, 2.0);

        if (outerPadding >= 2f)
        {
            if (ShadowEnabled && shOp > 0.01f)
            {
                float shR = radius + outerPadding * MathF.Min(0.98f, 0.62f * shSpread + 0.30f);
                using var shadowBrush = new CanvasRadialGradientBrush(sender, new CanvasGradientStop[]
                {
                    new() { Position = 0.68f, Color = Color.FromArgb((byte)Math.Clamp(shOp * 210f, 0, 220), 4, 3, 12) },
                    new() { Position = 0.86f, Color = Color.FromArgb((byte)Math.Clamp(shOp * 92f, 0, 140), 4, 3, 12) },
                    new() { Position = 1.00f, Color = Color.FromArgb(0, 4, 3, 12) }
                })
                {
                    Center = new Vector2(cx, cy + outerPadding * 0.28f),
                    RadiusX = shR,
                    RadiusY = shR
                };
                ds.FillCircle(cx, cy + outerPadding * 0.28f, shR, shadowBrush);
            }

            if (NeonRingEnabled && glowMul > 0.02f)
            {
                float glowR = radius + outerPadding * MathF.Min(0.98f, 0.65f * shSpread + 0.28f);
                byte g1 = (byte)Math.Clamp((IsHovered ? 105f : 68f) * glowMul, 0, 215);
                byte g2 = (byte)Math.Clamp((IsHovered ? 42f : 24f) * glowMul, 0, 120);
                using var outerGlow = new CanvasRadialGradientBrush(sender, new CanvasGradientStop[]
                {
                    new() { Position = 0.80f, Color = Color.FromArgb(g1, AccentColor.R, AccentColor.G, AccentColor.B) },
                    new() { Position = 0.93f, Color = Color.FromArgb(g2, EyeColor.R, EyeColor.G, EyeColor.B) },
                    new() { Position = 1.00f, Color = Color.FromArgb(0, AccentColor.R, AccentColor.G, AccentColor.B) }
                })
                {
                    Center = new Vector2(cx, cy),
                    RadiusX = glowR,
                    RadiusY = glowR
                };
                ds.FillCircle(cx, cy, glowR, outerGlow);
            }
        }

        bool isWorking = IsWorkingLoop || (_activeReaction == MascotReactionAction.BusyWorking && _reactionTimer > 0);
        bool isCelebrating = _activeReaction == MascotReactionAction.Celebrate && _reactionTimer > 0;
        bool isHappy = isCelebrating || (_activeReaction == MascotReactionAction.HappyJump && _reactionTimer > 0.15f);
        bool isWinking = _activeReaction == MascotReactionAction.WinkChirp && _reactionTimer > 0.15f;
        bool isCurious = _activeReaction == MascotReactionAction.CuriousPeek && _reactionTimer > 0.1f;

        // Recorte circular anti-aliased perfeito para todo o interior da esfera
        using (var clipGeom = CanvasGeometry.CreateCircle(sender, cx, cy, radius - 0.5f))
        using (var clipLayer = ds.CreateLayer(1.0f, clipGeom))
        {

        // 1. Esfera de fundo Liquid Glass profunda
        using (var bgBrush = new CanvasRadialGradientBrush(sender, new CanvasGradientStop[]
        {
            new() { Position = 0.0f, Color = BlendColor(VisorColor, AccentColor, 0.25f, 255) },
            new() { Position = 0.68f, Color = Darken(VisorColor, 0.72f) },
            new() { Position = 1.0f, Color = Darken(VisorColor, 0.42f) }
        }))
        {
            bgBrush.Center = new Vector2(cx - radius * 0.25f, cy - radius * 0.30f);
            bgBrush.RadiusX = radius * 1.15f;
            bgBrush.RadiusY = radius * 1.15f;
            ds.FillCircle(cx, cy, radius, bgBrush);
        }

        // 2. Onda sonora ao reagir/falar
        if (_soundWavePhase > 0.01f)
        {
            byte waveAlpha = (byte)Math.Clamp((1f - _soundWavePhase) * 185f, 0, 185);
            float waveR = radius * (0.45f + _soundWavePhase * 0.52f);
            ds.DrawCircle(cx, cy, waveR, Color.FromArgb(waveAlpha, EyeColor.R, EyeColor.G, EyeColor.B), 2.4f * scale);
        }

        // 3. Deslocamento de animação de repouso + Movimento musical rítmico
        bool musicPlayingNow = ReactToMusic && (IsMusicActive || _musicDemoTimer > 0);
        float idleBobY = IdleAnimation switch
        {
            MascotAnimationStyle.Breathing => MathF.Sin((float)_elapsed * 2.5f) * 1.7f * scale,
            MascotAnimationStyle.Floating => MathF.Sin((float)_elapsed * 2.1f) * 4.0f * scale,
            MascotAnimationStyle.Energetic => MathF.Abs(MathF.Sin((float)_elapsed * 5.2f)) * -3.5f * scale,
            MascotAnimationStyle.ZenCalm => MathF.Sin((float)_elapsed * 1.2f) * 1.1f * scale,
            MascotAnimationStyle.DiscoBounce => MathF.Abs(MathF.Sin((float)_elapsed * 6.0f)) * -4.2f * scale,
            MascotAnimationStyle.OrbitTilt => MathF.Cos((float)_elapsed * 2.2f) * 2.8f * scale,
            _ => 0f
        };

        float musicShiftX = 0f;
        float musicShiftY = 0f;
        if (musicPlayingNow && MusicMotionStyle != MascotMusicMotionStyle.None)
        {
            float lvl = Math.Clamp(_smoothedMusicLevel, 0.1f, 1.0f);
            switch (MusicMotionStyle)
            {
                case MascotMusicMotionStyle.HeadBob:
                    musicShiftY = (MathF.Sin((float)_elapsed * 11.0f) * 3.5f + lvl * 4.5f) * scale;
                    break;
                case MascotMusicMotionStyle.FullDance:
                    musicShiftX = MathF.Sin((float)_elapsed * 6.5f) * 5.0f * lvl * scale;
                    musicShiftY = -MathF.Abs(MathF.Sin((float)_elapsed * 6.5f)) * (4.0f + lvl * 5.5f) * scale;
                    break;
                case MascotMusicMotionStyle.GrooveSway:
                    musicShiftX = MathF.Sin((float)_elapsed * 4.4f) * 6.0f * (0.4f + lvl * 0.6f) * scale;
                    musicShiftY = MathF.Sin((float)_elapsed * 8.8f) * 2.0f * scale;
                    break;
                case MascotMusicMotionStyle.BounceBeat:
                    musicShiftY = -(lvl * 9.5f) * scale;
                    break;
                case MascotMusicMotionStyle.HypnoticSpin:
                    musicShiftX = MathF.Cos((float)_elapsed * 5.5f) * 4.5f * scale;
                    musicShiftY = MathF.Sin((float)_elapsed * 5.5f) * 3.8f * scale;
                    break;
            }
        }

        // 3b. Efeitos musicais de fundo (Ondas pulsantes / Arco-íris)
        if (musicPlayingNow && MusicEffectStyle != MascotMusicEffectStyle.None)
            DrawMusicBackgroundEffects(ds, cx, cy, radius, scale);

        // 4. Ombros / colar na base (contra-paralaxe)
        float bodyShiftX = -_headYaw * 3.5f * scale + musicShiftX * 0.45f;
        float bodyY = cy + radius * 0.64f + idleBobY * 0.35f;
        using (var bodyBrush = new CanvasLinearGradientBrush(sender, AccentColor, EyeColor)
        {
            StartPoint = new Vector2(cx - 24 * scale, bodyY - 12 * scale),
            EndPoint = new Vector2(cx + 24 * scale, bodyY + 26 * scale)
        })
        {
            ds.FillEllipse(cx + bodyShiftX, bodyY + 12f * scale, radius * 0.44f, radius * 0.30f, bodyBrush);
        }

        // 5. Cabeça 2.5D com giro (Roll + Yaw + Pitch + Bounce + Dança Musical)
        float headCenterX = cx + _headYaw * 4.5f * scale + musicShiftX;
        float headCenterY = cy + 2f * scale + idleBobY + musicShiftY + _bounceY * scale + _headPitch * 3.5f * scale;
        float headRx = radius * 0.50f;
        float headRy = radius * 0.46f;

        var saved = ds.Transform;
        ds.Transform = Matrix3x2.CreateRotation(_headRoll * (MathF.PI / 180f), new Vector2(headCenterX, headCenterY)) * saved;

        // 5a. Acessório superior conforme o estilo do rosto
        DrawHeadTopAccessory(ds, headCenterX, headCenterY, headRx, headRy, scale, isWorking, isCelebrating);

        // 5b. Orelhas / fones laterais com paralaxe 3D
        if (FaceStyle is not (MascotFaceStyle.KawaiiCat or MascotFaceStyle.CyberFox))
        {
            float leftEarX = headCenterX - headRx * (0.94f - _headYaw * 0.16f);
            float rightEarX = headCenterX + headRx * (0.94f + _headYaw * 0.16f);
            float earY = headCenterY + 1f * scale - _headPitch * 2.5f * scale;
            float leftEarW = 6.0f * scale * Math.Clamp(1.0f + _headYaw * 0.45f, 0.45f, 1.35f);
            float rightEarW = 6.0f * scale * Math.Clamp(1.0f - _headYaw * 0.45f, 0.45f, 1.35f);
            float earH = 11.5f * scale;

            ds.FillRoundedRectangle(leftEarX - leftEarW * 0.5f, earY - earH * 0.5f, leftEarW, earH, 3f * scale, 3f * scale, AccentColor);
            ds.FillRoundedRectangle(rightEarX - rightEarW * 0.5f, earY - earH * 0.5f, rightEarW, earH, 3f * scale, 3f * scale, AccentColor);
        }

        // 5c. Casco/cabeça com sombreamento 3D dinâmico
        using (var headBrush = new CanvasRadialGradientBrush(sender, new CanvasGradientStop[]
        {
            new() { Position = 0.0f, Color = Lighten(BodyColor, 0.18f) },
            new() { Position = 0.62f, Color = BodyColor },
            new() { Position = 1.0f, Color = Darken(BodyColor, 0.70f) }
        }))
        {
            headBrush.Center = new Vector2(headCenterX - _headYaw * 8f * scale - 6f * scale, headCenterY - _headPitch * 6f * scale - 10f * scale);
            headBrush.RadiusX = headRx * 1.25f;
            headBrush.RadiusY = headRy * 1.25f;
            ds.FillEllipse(headCenterX, headCenterY, headRx, headRy, headBrush);
        }

        // 5d. Visor facial 2.5D
        float faceX = headCenterX + _headYaw * (headRx * 0.30f);
        float faceY = headCenterY + 2f * scale + _headPitch * (headRy * 0.26f);
        float faceW = headRx * (1.44f - Math.Abs(_headYaw) * 0.14f);
        float faceH = headRy * (1.16f - Math.Abs(_headPitch) * 0.08f);

        using (var visorBrush = new CanvasLinearGradientBrush(sender, VisorColor, Lighten(VisorColor, 0.10f))
        {
            StartPoint = new Vector2(faceX, faceY - faceH * 0.5f),
            EndPoint = new Vector2(faceX, faceY + faceH * 0.5f)
        })
        {
            ds.FillRoundedRectangle(faceX - faceW * 0.5f, faceY - faceH * 0.5f, faceW, faceH, 14f * scale, 14f * scale, visorBrush);
        }
        ds.DrawRoundedRectangle(faceX - faceW * 0.5f, faceY - faceH * 0.5f, faceW, faceH, 14f * scale, 14f * scale,
            Color.FromArgb(140, EyeColor.R, EyeColor.G, EyeColor.B), 1.3f * scale);

        // 5e. Rosto (Olhos + Bochechas + Boca) OU contagem regressiva gigante nos 10s finais!
        if (TimerActive && TimerIsFinalCountdown && !string.IsNullOrWhiteSpace(TimerDisplayText))
        {
            DrawVisorFinalCountdown(ds, faceX, faceY, faceW, faceH, scale);
        }
        else
        {
            DrawFaceFeatures(ds, faceX, faceY, faceW, faceH, scale, isHappy, isWinking, isWorking, isCurious);
        }

        // 5f. Fones de ouvido néon pulsantes quando há música tocando
        if (musicPlayingNow && MusicHeadphonesEnabled)
            DrawMusicHeadphones(ds, headCenterX, headCenterY, headRx, headRy, scale);

        ds.Transform = saved;

        // 6. Efeitos em primeiro plano (Celebração, Corações, Trabalhando, Equalizador & Notas Musicais)
        if (_activeReaction == MascotReactionAction.HeartBurst && _reactionTimer > 0)
            DrawHeartBurst(ds, cx, cy, radius, scale);
        else if (isCelebrating)
            DrawCelebrationSparkles(ds, cx, cy, radius, scale);
        else if (isWorking)
            DrawWorkingOrbit(ds, cx, cy, radius, scale);

        if (musicPlayingNow && MusicEffectStyle != MascotMusicEffectStyle.None)
            DrawMusicForegroundEffects(ds, cx, cy, radius, scale);

        // 7. Brilho especular superior do vidro (ajustável)
        float sheenOp = (float)Math.Clamp(GlassSheenOpacity, 0.0, 1.0);
        if (sheenOp > 0.01f)
        {
            using var sheenBrush = new CanvasLinearGradientBrush(sender,
                Color.FromArgb((byte)Math.Clamp(sheenOp * 160f, 0, 190), 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255))
            {
                StartPoint = new Vector2(cx, cy - radius + 2f * scale),
                EndPoint = new Vector2(cx, cy - radius * 0.18f)
            };
            ds.FillEllipse(cx, cy - radius * 0.66f, radius * 0.62f, radius * 0.25f, sheenBrush);
        }

        } // fim do clipLayer circular perfeito

        // 8. Borda Neon rotativa anti-aliased de alta resolução ao redor do círculo (espessura, opacidade, brilho e fio interno ajustáveis)
        float ringOp = (float)Math.Clamp(RingOpacity, 0.0, 1.0);
        if (NeonRingEnabled && ringOp > 0.01f)
        {
            float angle = (float)(_elapsed * (isWorking ? 4.2 : 1.4));
            Vector2 gStart = new(cx + MathF.Cos(angle) * radius, cy + MathF.Sin(angle) * radius);
            Vector2 gEnd = new(cx - MathF.Cos(angle) * radius, cy - MathF.Sin(angle) * radius);

            using var ringBrush = new CanvasLinearGradientBrush(sender, new CanvasGradientStop[]
            {
                new() { Position = 0.0f, Color = EyeColor },
                new() { Position = 0.5f, Color = AccentColor },
                new() { Position = 1.0f, Color = CheekColor }
            })
            {
                StartPoint = gStart,
                EndPoint = gEnd,
                Opacity = ringOp
            };

            float baseT = (float)Math.Clamp(RingThickness, 0.5, 6.0);
            float ringT = (_isHoveredOrActive(isWorking, isCelebrating) ? baseT * 1.25f : baseT) * scale;
            // Halo macio sobre o anel + núcleo cristalino subpixel
            if (glowMul > 0.02f)
            {
                byte haloA = (byte)Math.Clamp(95f * glowMul * ringOp, 0, 210);
                using var haloBrush = new CanvasLinearGradientBrush(sender, new CanvasGradientStop[]
                {
                    new() { Position = 0.0f, Color = Color.FromArgb(haloA, EyeColor.R, EyeColor.G, EyeColor.B) },
                    new() { Position = 0.5f, Color = Color.FromArgb(haloA, AccentColor.R, AccentColor.G, AccentColor.B) },
                    new() { Position = 1.0f, Color = Color.FromArgb(haloA, CheekColor.R, CheekColor.G, CheekColor.B) }
                }) { StartPoint = gStart, EndPoint = gEnd };
                ds.DrawCircle(cx, cy, radius - ringT * 0.45f, haloBrush, ringT * (1.6f + 0.6f * glowMul));
            }
            ds.DrawCircle(cx, cy, radius - ringT * 0.45f, ringBrush, ringT);

            float rimOp = (float)Math.Clamp(InnerRimOpacity, 0.0, 1.0);
            if (rimOp > 0.01f)
            {
                ds.DrawCircle(cx, cy, radius - ringT - 0.5f * scale,
                    Color.FromArgb((byte)Math.Clamp(rimOp * 175f, 0, 220), 255, 255, 255), 0.85f * scale);
            }
        }

        if (TimerActive && !string.IsNullOrWhiteSpace(TimerDisplayText))
            DrawRobotTimerOverlay(ds, cx, cy, radius, scale);
    }

    private void DrawVisorFinalCountdown(CanvasDrawingSession ds, float fx, float fy, float fw, float fh, float scale)
    {
        // Mostra número grande animado pulsando direto no visor nos últimos 10 segundos!
        string numText = TimerDisplayText.StartsWith("00:") ? TimerDisplayText[3..].TrimStart('0') : TimerDisplayText;
        if (string.IsNullOrEmpty(numText)) numText = "0";

        float pop = 1.0f + _timerDigitPulse * 0.28f;
        using var fmt = new CanvasTextFormat
        {
            FontFamily = "Segoe UI Variable Display",
            FontSize = Math.Max(14f, 24f * scale * pop),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            VerticalAlignment = CanvasVerticalAlignment.Center
        };

        Color glowCol = Color.FromArgb(110, CheekColor.R, CheekColor.G, CheekColor.B);
        ds.DrawText(numText, fx, fy + 1f * scale, glowCol, fmt);
        ds.DrawText(numText, fx, fy, Colors.White, fmt);
    }

    private void DrawRobotTimerOverlay(CanvasDrawingSession ds, float cx, float cy, float radius, float scale)
    {
        // Arco luminoso de progresso do timer/cronômetro ao redor da bolha
        float progress = (float)Math.Clamp(TimerProgress, 0.02, 1.0);
        float arcR = radius - 3.0f * scale;
        float startRad = -MathF.PI * 0.5f;
        float sweepRad = progress * MathF.PI * 2f;

        using (var pb = new CanvasPathBuilder(ds))
        {
            int segs = Math.Max(8, (int)(progress * 48));
            for (int i = 0; i <= segs; i++)
            {
                float a = startRad + sweepRad * (i / (float)segs);
                float px = cx + MathF.Cos(a) * arcR;
                float py = cy + MathF.Sin(a) * arcR;
                if (i == 0) pb.BeginFigure(px, py);
                else pb.AddLine(px, py);
            }
            pb.EndFigure(CanvasFigureLoop.Open);
            using var arcGeom = CanvasGeometry.CreatePath(pb);
            Color arcCol = TimerIsFinalCountdown ? CheekColor : Color.FromArgb(255, 74, 222, 128);
            ds.DrawGeometry(arcGeom, arcCol, 3.8f * scale, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });
        }

        // Placar digital animado com pulso a cada segundo na parte inferior do círculo
        float pulseScale = 1.0f + _timerDigitPulse * 0.14f;
        float pillW = radius * 1.12f * pulseScale;
        float pillH = 20f * scale * pulseScale;
        float pillX = cx - pillW * 0.5f;
        float pillY = cy + radius * 0.44f - pillH * 0.5f;

        ds.FillRoundedRectangle(pillX, pillY, pillW, pillH, pillH * 0.5f, pillH * 0.5f, Color.FromArgb(225, 16, 11, 32));
        ds.DrawRoundedRectangle(pillX, pillY, pillW, pillH, pillH * 0.5f, pillH * 0.5f,
            TimerIsFinalCountdown ? CheekColor : EyeColor, 1.3f * scale);

        using var fmt = new CanvasTextFormat
        {
            FontFamily = "Cascadia Mono",
            FontSize = Math.Max(9f, 11.5f * scale * pulseScale),
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            VerticalAlignment = CanvasVerticalAlignment.Center
        };
        ds.DrawText(TimerDisplayText, cx, pillY + pillH * 0.5f, Colors.White, fmt);
    }

    private bool _isHoveredOrActive(bool isWorking, bool isCelebrating) => IsHovered || isWorking || isCelebrating;

    private void DrawHeadTopAccessory(
        CanvasDrawingSession ds, float hx, float hy, float hrx, float hry, float scale, bool isWorking, bool isCelebrating)
    {
        if (FaceStyle == MascotFaceStyle.KawaiiCat)
        {
            // Orelhas de gatinho fofas com paralaxe 3D
            float shift = -_headYaw * 4f * scale;
            DrawCatEar(ds, hx - hrx * 0.56f + shift, hy - hry * 0.68f, -1f, scale);
            DrawCatEar(ds, hx + hrx * 0.56f + shift, hy - hry * 0.68f, 1f, scale);
            return;
        }

        if (FaceStyle == MascotFaceStyle.CyberFox)
        {
            // Orelhas pontudas altas de raposa néon
            float shift = -_headYaw * 4.5f * scale;
            DrawFoxEar(ds, hx - hrx * 0.54f + shift, hy - hry * 0.65f, -1f, scale);
            DrawFoxEar(ds, hx + hrx * 0.54f + shift, hy - hry * 0.65f, 1f, scale);
            return;
        }

        if (FaceStyle == MascotFaceStyle.DevilImp)
        {
            // Chifrinhos néon curvados
            float shift = -_headYaw * 4f * scale;
            DrawImpHorn(ds, hx - hrx * 0.48f + shift, hy - hry * 0.72f, -1f, scale);
            DrawImpHorn(ds, hx + hrx * 0.48f + shift, hy - hry * 0.72f, 1f, scale);
            return;
        }

        if (FaceStyle == MascotFaceStyle.CyberNinja)
        {
            // Bandana ninja néon com laços ao vento
            float bandY = hy - hry * 0.52f;
            ds.FillRoundedRectangle(hx - hrx * 0.96f, bandY - 3.5f * scale, hrx * 1.92f, 7f * scale, 3f * scale, 3f * scale, AccentColor);
            ds.FillRoundedRectangle(hx - 7f * scale + _headYaw * 5f * scale, bandY - 2.6f * scale, 14f * scale, 5.2f * scale, 2f * scale, 2f * scale, EyeColor);
            float wave = MathF.Sin((float)_elapsed * 5.2f) * 3f * scale;
            ds.DrawLine(hx + hrx * 0.88f, bandY, hx + hrx * 1.25f, bandY + 4f * scale + wave, AccentColor, 3.2f * scale);
            ds.DrawLine(hx + hrx * 0.88f, bandY + 2f * scale, hx + hrx * 1.18f, bandY + 9f * scale - wave, CheekColor, 2.4f * scale);
            return;
        }

        if (FaceStyle == MascotFaceStyle.AstroHelmet)
        {
            // Anel orbital de capacete espacial + mini estrela
            ds.DrawEllipse(hx, hy, hrx * 1.16f, hry * 1.14f, Color.FromArgb(120, EyeColor.R, EyeColor.G, EyeColor.B), 1.8f * scale);
            float sx = hx + MathF.Cos((float)_elapsed * 2.2f) * hrx * 1.14f;
            float sy = hy - hry * 0.95f + MathF.Sin((float)_elapsed * 2.2f) * 4f * scale;
            ds.FillCircle(sx, sy, 3.2f * scale, EyeColor);
            return;
        }

        if (FaceStyle == MascotFaceStyle.SleepyCozy)
        {
            // Mini Zzz flutuando suavemente
            float zPhase = (float)((_elapsed * 0.65) % 1.0);
            float zx = hx + hrx * 0.62f + zPhase * 7f * scale;
            float zy = hy - hry * 0.78f - zPhase * 10f * scale;
            byte za = (byte)Math.Clamp((1f - zPhase) * 210f, 0, 210);
            using var fmt = new CanvasTextFormat { FontFamily = "Segoe UI Variable Display", FontSize = Math.Max(8f, 10f * scale), FontWeight = Microsoft.UI.Text.FontWeights.Bold };
            ds.DrawText("z", zx, zy, Color.FromArgb(za, EyeColor.R, EyeColor.G, EyeColor.B), fmt);
            return;
        }

        if (FaceStyle == MascotFaceStyle.MinimalHalo)
        {
            // Auréola flutuante néon
            float haloY = hy - hry - 7f * scale + MathF.Sin((float)_elapsed * 3.5f) * 1.5f * scale;
            ds.DrawEllipse(hx - _headYaw * 4f * scale, haloY, hrx * 0.58f, 3.6f * scale, EyeColor, 2.2f * scale);
            return;
        }

        // Antena clássica com esfera luminosa
        float antBaseX = hx - _headYaw * 5f * scale;
        float antBaseY = hy - hry + 2f * scale;
        float antTipX = antBaseX - _headYaw * 6f * scale + MathF.Sin((float)_elapsed * (isWorking ? 12f : 4.2f)) * 2.2f * scale;
        float antTipY = antBaseY - 11.5f * scale + Math.Abs(_headPitch) * 2f * scale;

        ds.DrawLine(antBaseX, antBaseY, antTipX, antTipY, Color.FromArgb(220, 203, 213, 225), 2.3f * scale);
        Color orb = isCelebrating ? CheekColor : (isWorking ? AccentColor : EyeColor);
        ds.FillCircle(antTipX, antTipY, 6.2f * scale, Color.FromArgb(75, orb.R, orb.G, orb.B));
        ds.FillCircle(antTipX, antTipY, 3.6f * scale, orb);
    }

    private void DrawCatEar(CanvasDrawingSession ds, float x, float y, float side, float scale)
    {
        using var outer = new CanvasPathBuilder(ds);
        outer.BeginFigure(x - 8f * scale * side, y + 6f * scale);
        outer.AddLine(x + 2f * scale * side, y - 12f * scale);
        outer.AddLine(x + 11f * scale * side, y + 7f * scale);
        outer.EndFigure(CanvasFigureLoop.Closed);
        using var outerGeom = CanvasGeometry.CreatePath(outer);
        ds.FillGeometry(outerGeom, AccentColor);

        using var inner = new CanvasPathBuilder(ds);
        inner.BeginFigure(x - 4f * scale * side, y + 4f * scale);
        inner.AddLine(x + 1.5f * scale * side, y - 6f * scale);
        inner.AddLine(x + 6.5f * scale * side, y + 4f * scale);
        inner.EndFigure(CanvasFigureLoop.Closed);
        using var innerGeom = CanvasGeometry.CreatePath(inner);
        ds.FillGeometry(innerGeom, CheekColor);
    }

    private void DrawFoxEar(CanvasDrawingSession ds, float x, float y, float side, float scale)
    {
        using var outer = new CanvasPathBuilder(ds);
        outer.BeginFigure(x - 7f * scale * side, y + 6f * scale);
        outer.AddLine(x + 4f * scale * side, y - 16f * scale);
        outer.AddLine(x + 11f * scale * side, y + 6f * scale);
        outer.EndFigure(CanvasFigureLoop.Closed);
        using var outerGeom = CanvasGeometry.CreatePath(outer);
        ds.FillGeometry(outerGeom, AccentColor);

        using var inner = new CanvasPathBuilder(ds);
        inner.BeginFigure(x - 3f * scale * side, y + 4f * scale);
        inner.AddLine(x + 3.2f * scale * side, y - 9.5f * scale);
        inner.AddLine(x + 6.8f * scale * side, y + 4f * scale);
        inner.EndFigure(CanvasFigureLoop.Closed);
        using var innerGeom = CanvasGeometry.CreatePath(inner);
        ds.FillGeometry(innerGeom, Colors.White);
    }

    private void DrawImpHorn(CanvasDrawingSession ds, float x, float y, float side, float scale)
    {
        using var horn = new CanvasPathBuilder(ds);
        horn.BeginFigure(x - 4.5f * scale * side, y + 5f * scale);
        horn.AddQuadraticBezier(new Vector2(x + 7f * scale * side, y - 3f * scale), new Vector2(x + 5f * scale * side, y - 13f * scale));
        horn.AddQuadraticBezier(new Vector2(x + 1.5f * scale * side, y - 3f * scale), new Vector2(x + 5.5f * scale * side, y + 5f * scale));
        horn.EndFigure(CanvasFigureLoop.Closed);
        using var geom = CanvasGeometry.CreatePath(horn);
        ds.FillGeometry(geom, CheekColor);
    }

    private void DrawFaceFeatures(
        CanvasDrawingSession ds, float fx, float fy, float fw, float fh, float scale,
        bool isHappy, bool isWinking, bool isWorking, bool isCurious)
    {
        float eyeSpacing = fw * 0.25f;
        float eyeY = fy - fh * 0.08f;
        float leftX = fx - eyeSpacing;
        float rightX = fx + eyeSpacing;

        float leftScaleX = Math.Clamp(1.0f - _headYaw * 0.18f, 0.78f, 1.15f);
        float rightScaleX = Math.Clamp(1.0f + _headYaw * 0.18f, 0.78f, 1.15f);

        if (FaceStyle == MascotFaceStyle.CyclopsNeon)
        {
            // Olho único central estilo sci-fi com abertura de lente
            DrawCyclopsEye(ds, fx, eyeY + 1f * scale, 11.5f * scale, isHappy, isWorking, scale);
        }
        else if (FaceStyle == MascotFaceStyle.CoolShades)
        {
            // Óculos escuros néon espelhados com reflexo deslizante!
            float gW = fw * 0.40f;
            float gH = 12.5f * scale;
            float lx = leftX - gW * 0.5f + _eyeX * 2.2f * scale;
            float rx2 = rightX - gW * 0.5f + _eyeX * 2.2f * scale;
            float gy = eyeY - gH * 0.5f + _eyeY * 1.8f * scale;

            Color lensFill = Color.FromArgb(235, 10, 12, 24);
            ds.FillRoundedRectangle(lx, gy, gW, gH, 3.5f * scale, 3.5f * scale, lensFill);
            ds.FillRoundedRectangle(rx2, gy, gW, gH, 3.5f * scale, 3.5f * scale, lensFill);
            ds.DrawRoundedRectangle(lx, gy, gW, gH, 3.5f * scale, 3.5f * scale, EyeColor, 1.8f * scale);
            ds.DrawRoundedRectangle(rx2, gy, gW, gH, 3.5f * scale, 3.5f * scale, EyeColor, 1.8f * scale);
            ds.DrawLine(lx + gW, gy + gH * 0.38f, rx2, gy + gH * 0.38f, EyeColor, 2.0f * scale);

            // Reflexo néon deslizando nas lentes
            float sweep = (float)((_elapsed * 0.85) % 1.0);
            float sx1 = lx + sweep * (gW - 3f * scale);
            float sx2 = rx2 + sweep * (gW - 3f * scale);
            Color glint = Color.FromArgb(145, 255, 255, 255);
            ds.DrawLine(sx1, gy + 2f * scale, sx1 + 3f * scale, gy + gH - 2f * scale, glint, 1.6f * scale);
            ds.DrawLine(sx2, gy + 2f * scale, sx2 + 3f * scale, gy + gH - 2f * scale, glint, 1.6f * scale);
        }
        else if (FaceStyle == MascotFaceStyle.CyberNinja)
        {
            // Olhos ninja inclinados brilhantes super focados
            DrawSlantedEye(ds, leftX, eyeY, -1f, scale, isHappy, false, EyeColor);
            DrawSlantedEye(ds, rightX, eyeY, 1f, scale, isHappy, isWinking, EyeColor);
        }
        else if (FaceStyle == MascotFaceStyle.SleepyCozy)
        {
            // Olhos relaxados meio fechados estilo zen sonolento
            DrawStandardEye(ds, leftX, eyeY, 7.6f * scale * leftScaleX, 7.2f * scale, isHappy, false, isWorking, scale);
            DrawStandardEye(ds, rightX, eyeY, 7.6f * scale * rightScaleX, 7.2f * scale, isHappy, isWinking, isWorking, scale);
            if (!isHappy)
            {
                ds.FillRectangle(leftX - 8.5f * scale, eyeY - 8f * scale, 17f * scale, 7.2f * scale, VisorColor);
                ds.FillRectangle(rightX - 8.5f * scale, eyeY - 8f * scale, 17f * scale, 7.2f * scale, VisorColor);
                ds.DrawLine(leftX - 7.5f * scale, eyeY - 0.8f * scale, leftX + 7.5f * scale, eyeY - 0.8f * scale, EyeColor, 1.8f * scale);
                ds.DrawLine(rightX - 7.5f * scale, eyeY - 0.8f * scale, rightX + 7.5f * scale, eyeY - 0.8f * scale, EyeColor, 1.8f * scale);
            }
        }
        else if (FaceStyle == MascotFaceStyle.AstroHelmet)
        {
            // Olhos estrelados brilhantes
            DrawStandardEye(ds, leftX, eyeY, 8.2f * scale * leftScaleX, 9.2f * scale, isHappy, false, isWorking, scale);
            DrawStandardEye(ds, rightX, eyeY, 8.2f * scale * rightScaleX, 9.2f * scale, isHappy, isWinking, isWorking, scale);
            if (!isHappy && _blinkAmount < 0.4f)
            {
                DrawMiniStar(ds, leftX + _eyeX * 3f * scale, eyeY + _eyeY * 2.5f * scale, 3.0f * scale, Colors.White);
                DrawMiniStar(ds, rightX + _eyeX * 3f * scale, eyeY + _eyeY * 2.5f * scale, 3.0f * scale, Colors.White);
            }
        }
        else if (FaceStyle == MascotFaceStyle.DevilImp)
        {
            // Olhos travessos com sobrancelhas em V + brilho rosa/ciano
            DrawStandardEye(ds, leftX, eyeY, 8.0f * scale * leftScaleX, 8.6f * scale, isHappy, false, isWorking, scale);
            DrawStandardEye(ds, rightX, eyeY, 8.0f * scale * rightScaleX, 8.6f * scale, isHappy, isWinking, isWorking, scale);
            ds.DrawLine(leftX - 6f * scale, eyeY - 11.5f * scale, leftX + 6f * scale, eyeY - 7.5f * scale, CheekColor, 2.0f * scale);
            ds.DrawLine(rightX - 6f * scale, eyeY - 7.5f * scale, rightX + 6f * scale, eyeY - 11.5f * scale, CheekColor, 2.0f * scale);
        }
        else if (FaceStyle == MascotFaceStyle.PixelRetro)
        {
            // Olhos estilo LED 8-bit
            DrawPixelEye(ds, leftX, eyeY, scale, isHappy, false, isWorking);
            DrawPixelEye(ds, rightX, eyeY, scale, isHappy, isWinking, isWorking);
        }
        else if (FaceStyle == MascotFaceStyle.MinimalHalo)
        {
            // Olhos em anel néon minimalista
            DrawRingEye(ds, leftX, eyeY, 6.8f * scale * leftScaleX, 7.6f * scale, isHappy, false, isWorking, scale);
            DrawRingEye(ds, rightX, eyeY, 6.8f * scale * rightScaleX, 7.6f * scale, isHappy, isWinking, isWorking, scale);
        }
        else
        {
            // CyberBuddy, KawaiiCat, HappyBot
            float rx = (FaceStyle == MascotFaceStyle.KawaiiCat ? 8.6f : 8.0f) * scale;
            float ry = (FaceStyle == MascotFaceStyle.KawaiiCat ? 9.6f : 8.9f) * scale;
            DrawStandardEye(ds, leftX, eyeY, rx * leftScaleX, ry, isHappy, false, isWorking, scale);
            DrawStandardEye(ds, rightX, eyeY, rx * rightScaleX, ry, isHappy, isWinking, isWorking, scale);

            if (FaceStyle == MascotFaceStyle.HappyBot || isCurious)
            {
                // Sobrancelhas expressivas
                float browLift = isCurious ? -3.0f * scale : 0f;
                ds.DrawLine(leftX - 6f * scale, eyeY - 10.5f * scale, leftX + 5f * scale, eyeY - 11.2f * scale, EyeColor, 1.8f * scale);
                ds.DrawLine(rightX - 5f * scale, eyeY - 11.2f * scale + browLift, rightX + 6f * scale, eyeY - 10.5f * scale + browLift, EyeColor, 1.8f * scale);
            }
        }

        // Bochechas rosadas
        byte blushA = (byte)(isHappy || IsHovered ? 145 : 75);
        Color blush = Color.FromArgb(blushA, CheekColor.R, CheekColor.G, CheekColor.B);
        ds.FillEllipse(leftX - 4f * scale, fy + fh * 0.18f, 4.6f * scale, 2.6f * scale, blush);
        ds.FillEllipse(rightX + 4f * scale, fy + fh * 0.18f, 4.6f * scale, 2.6f * scale, blush);

        // Bigodes para KawaiiCat e CyberFox
        if (FaceStyle is MascotFaceStyle.KawaiiCat or MascotFaceStyle.CyberFox)
        {
            Color wColor = Color.FromArgb(165, EyeColor.R, EyeColor.G, EyeColor.B);
            ds.DrawLine(leftX - 11f * scale, fy + 4f * scale, leftX - 4f * scale, fy + 5f * scale, wColor, 1.2f * scale);
            ds.DrawLine(rightX + 4f * scale, fy + 5f * scale, rightX + 11f * scale, fy + 4f * scale, wColor, 1.2f * scale);
        }

        // Boca
        DrawMouth(ds, fx, fy + fh * 0.24f, scale, isHappy, isWorking, isCurious);
    }

    private void DrawSlantedEye(CanvasDrawingSession ds, float cx, float cy, float side, float scale, bool happy, bool wink, Color col)
    {
        if (wink || _blinkAmount > 0.72f)
        {
            ds.DrawLine(cx - 6f * scale, cy, cx + 6f * scale, cy, col, 2.2f * scale);
            return;
        }
        float px = cx + _eyeX * 3f * scale;
        float py = cy + _eyeY * 2.2f * scale;
        using var pb = new CanvasPathBuilder(ds);
        pb.BeginFigure(px - 7.5f * scale, py - (side < 0 ? 3.5f : 0.8f) * scale);
        pb.AddLine(px + 7.5f * scale, py - (side < 0 ? 0.8f : 3.5f) * scale);
        pb.AddLine(px + 5.5f * scale, py + 4.2f * scale);
        pb.AddLine(px - 5.5f * scale, py + 4.2f * scale);
        pb.EndFigure(CanvasFigureLoop.Closed);
        using var g = CanvasGeometry.CreatePath(pb);
        ds.FillGeometry(g, col);
        ds.FillCircle(px + _eyeX * 1.4f * scale, py + 0.5f * scale, 2.2f * scale, Colors.White);
    }

    private static void DrawMiniStar(CanvasDrawingSession ds, float x, float y, float r, Color col)
    {
        ds.DrawLine(x - r, y, x + r, y, col, MathF.Max(1f, r * 0.42f));
        ds.DrawLine(x, y - r, x, y + r, col, MathF.Max(1f, r * 0.42f));
    }

    private void DrawStandardEye(
        CanvasDrawingSession ds, float cx, float cy, float rx, float ry,
        bool happyArc, bool wink, bool working, float scale)
    {
        if (happyArc || wink)
        {
            using var pb = new CanvasPathBuilder(ds);
            pb.BeginFigure(cx - rx * 0.82f, cy + 1.5f * scale);
            pb.AddQuadraticBezier(new Vector2(cx, cy - ry * 0.9f), new Vector2(cx + rx * 0.82f, cy + 1.5f * scale));
            pb.EndFigure(CanvasFigureLoop.Open);
            using var geom = CanvasGeometry.CreatePath(pb);
            ds.DrawGeometry(geom, EyeColor, 2.6f * scale, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });
            return;
        }

        if (working)
        {
            // Olho girando como indicador de cópia/trabalho
            float spin = (float)(_elapsed * 8.0);
            ds.DrawCircle(cx, cy, rx * 0.72f, Color.FromArgb(65, EyeColor.R, EyeColor.G, EyeColor.B), 2.2f * scale);
            ds.FillCircle(cx + MathF.Cos(spin) * rx * 0.72f, cy + MathF.Sin(spin) * rx * 0.72f, 2.6f * scale, EyeColor);
            return;
        }

        float open = Math.Clamp(1.0f - _blinkAmount, 0.06f, 1.0f);
        float curRy = ry * open;
        if (open <= 0.14f)
        {
            ds.DrawLine(cx - rx * 0.85f, cy, cx + rx * 0.85f, cy, EyeColor, 2.2f * scale);
            return;
        }

        ds.FillEllipse(cx, cy, rx + 1.2f * scale, curRy + 1.2f * scale, Color.FromArgb(45, EyeColor.R, EyeColor.G, EyeColor.B));
        ds.FillEllipse(cx, cy, rx, curRy, Color.FromArgb(255, 240, 249, 255));

        float px = _eyeX * (rx * 0.44f);
        float py = _eyeY * (curRy * 0.42f);
        float irisR = Math.Min(rx, curRy) * 0.62f;

        ds.FillCircle(cx + px, cy + py, irisR, EyeColor);
        ds.FillCircle(cx + px * 1.08f, cy + py * 1.08f, irisR * 0.56f, Color.FromArgb(255, 10, 16, 30));

        if (open > 0.45f)
        {
            ds.FillCircle(cx + px - irisR * 0.34f, cy + py - irisR * 0.36f, Math.Max(1.2f, irisR * 0.32f), Colors.White);
            ds.FillCircle(cx + px + irisR * 0.28f, cy + py + irisR * 0.25f, Math.Max(0.8f, irisR * 0.16f), Color.FromArgb(190, 255, 255, 255));
        }
    }

    private void DrawPixelEye(CanvasDrawingSession ds, float cx, float cy, float scale, bool happy, bool wink, bool working)
    {
        float p = 2.6f * scale;
        float ox = _eyeX * 2.8f * scale;
        float oy = _eyeY * 2.2f * scale;

        if (happy || wink)
        {
            ds.FillRectangle(cx - 2 * p, cy, p, p, EyeColor);
            ds.FillRectangle(cx - p, cy - p, p, p, EyeColor);
            ds.FillRectangle(cx, cy - p, p, p, EyeColor);
            ds.FillRectangle(cx + p, cy, p, p, EyeColor);
            return;
        }

        if (_blinkAmount > 0.65f)
        {
            ds.FillRectangle(cx - 2 * p, cy, 4 * p, p, EyeColor);
            return;
        }

        Color c = working && ((int)(_elapsed * 10) % 2 == 0) ? AccentColor : EyeColor;
        ds.FillRectangle(cx - 1.5f * p + ox, cy - 1.8f * p + oy, 3 * p, 3.6f * p, c);
        ds.FillRectangle(cx - 0.8f * p + ox, cy - 1.2f * p + oy, p, p, Colors.White);
    }

    private void DrawRingEye(
        CanvasDrawingSession ds, float cx, float cy, float rx, float ry,
        bool happy, bool wink, bool working, float scale)
    {
        if (happy || wink)
        {
            using var pb = new CanvasPathBuilder(ds);
            pb.BeginFigure(cx - rx * 0.8f, cy + 1f * scale);
            pb.AddQuadraticBezier(new Vector2(cx, cy - ry * 0.85f), new Vector2(cx + rx * 0.8f, cy + 1f * scale));
            pb.EndFigure(CanvasFigureLoop.Open);
            using var geom = CanvasGeometry.CreatePath(pb);
            ds.DrawGeometry(geom, EyeColor, 2.4f * scale);
            return;
        }

        float open = Math.Clamp(1.0f - _blinkAmount, 0.08f, 1.0f);
        float px = _eyeX * 3.5f * scale;
        float py = _eyeY * 3.0f * scale;
        Color ringCol = working ? AccentColor : EyeColor;
        ds.DrawEllipse(cx + px, cy + py, rx * 0.78f, ry * 0.78f * open, ringCol, 2.4f * scale);
        if (open > 0.35f)
            ds.FillCircle(cx + px * 1.25f, cy + py * 1.25f, 2.2f * scale, Colors.White);
    }

    private void DrawCyclopsEye(CanvasDrawingSession ds, float cx, float cy, float r, bool happy, bool working, float scale)
    {
        float open = Math.Clamp(1.0f - _blinkAmount, 0.08f, 1.0f);
        ds.FillEllipse(cx, cy, r, r * open, Color.FromArgb(45, EyeColor.R, EyeColor.G, EyeColor.B));
        ds.DrawEllipse(cx, cy, r, r * open, EyeColor, 2.2f * scale);

        if (open <= 0.16f) return;

        float px = _eyeX * r * 0.42f;
        float py = _eyeY * r * 0.38f * open;

        if (working)
        {
            float a = (float)(_elapsed * 9.0);
            ds.DrawCircle(cx + px, cy + py, r * 0.48f, AccentColor, 2.2f * scale);
            ds.FillCircle(cx + px + MathF.Cos(a) * r * 0.48f, cy + py + MathF.Sin(a) * r * 0.48f, 2.5f * scale, Colors.White);
        }
        else
        {
            float irisR = (happy ? r * 0.56f : r * 0.48f) * open;
            ds.FillCircle(cx + px, cy + py, irisR, EyeColor);
            ds.FillCircle(cx + px * 1.1f, cy + py * 1.1f, irisR * 0.48f, Color.FromArgb(255, 10, 16, 30));
            ds.FillCircle(cx + px - irisR * 0.32f, cy + py - irisR * 0.32f, 2.2f * scale, Colors.White);
        }
    }

    private void DrawMouth(CanvasDrawingSession ds, float cx, float cy, float scale, bool isHappy, bool isWorking, bool isCurious)
    {
        if (_talkEnergy > 0.08f)
        {
            float mod = 0.55f + 0.45f * MathF.Abs(MathF.Sin((float)_elapsed * 26f));
            float openH = (2.2f + _talkEnergy * 4.8f) * mod * scale;
            float openW = (5.2f + _talkEnergy * 2.2f) * scale;
            ds.FillEllipse(cx, cy + 1f * scale, openW, openH, CheekColor);
            ds.DrawEllipse(cx, cy + 1f * scale, openW, openH, EyeColor, 1.2f * scale);
            return;
        }

        if (isCurious)
        {
            ds.DrawCircle(cx, cy + 1f * scale, 3.0f * scale, EyeColor, 1.8f * scale);
            return;
        }

        if (isWorking)
        {
            // Boca ondulada concentrada
            ds.DrawLine(cx - 5f * scale, cy + 1f * scale, cx + 5f * scale, cy + 1f * scale, AccentColor, 2.0f * scale);
            return;
        }

        if (FaceStyle == MascotFaceStyle.KawaiiCat)
        {
            // Boca ":3" de gatinho
            using var pb = new CanvasPathBuilder(ds);
            pb.BeginFigure(cx - 6.5f * scale, cy);
            pb.AddQuadraticBezier(new Vector2(cx - 3.2f * scale, cy + 4.5f * scale), new Vector2(cx, cy + 0.5f * scale));
            pb.AddQuadraticBezier(new Vector2(cx + 3.2f * scale, cy + 4.5f * scale), new Vector2(cx + 6.5f * scale, cy));
            pb.EndFigure(CanvasFigureLoop.Open);
            using var geom = CanvasGeometry.CreatePath(pb);
            ds.DrawGeometry(geom, EyeColor, 1.9f * scale, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });
            return;
        }

        if (FaceStyle == MascotFaceStyle.PixelRetro)
        {
            float p = 2.2f * scale;
            ds.FillRectangle(cx - 2.5f * p, cy, p, p, EyeColor);
            ds.FillRectangle(cx - 1.5f * p, cy + p, 3 * p, p, EyeColor);
            ds.FillRectangle(cx + 1.5f * p, cy, p, p, EyeColor);
            return;
        }

        float smileW = (isHappy || IsHovered ? 7.8f : 6.0f) * scale;
        float smileD = (isHappy || IsHovered ? 4.6f : 2.8f) * scale;
        using var mpb = new CanvasPathBuilder(ds);
        mpb.BeginFigure(cx - smileW, cy);
        mpb.AddQuadraticBezier(new Vector2(cx, cy + smileD * 1.5f), new Vector2(cx + smileW, cy));
        mpb.EndFigure(CanvasFigureLoop.Open);
        using var mgeom = CanvasGeometry.CreatePath(mpb);
        ds.DrawGeometry(mgeom, EyeColor, 2.0f * scale, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });
    }

    private void DrawCelebrationSparkles(CanvasDrawingSession ds, float cx, float cy, float radius, float scale)
    {
        for (int i = 0; i < 6; i++)
        {
            float a = (float)(_elapsed * 3.5 + i * Math.PI / 3.0);
            float dist = radius * (0.62f + 0.22f * MathF.Sin((float)_elapsed * 8f + i));
            float sx = cx + MathF.Cos(a) * dist;
            float sy = cy + MathF.Sin(a) * dist;
            Color c = (i % 3) switch { 0 => EyeColor, 1 => CheekColor, _ => Color.FromArgb(255, 250, 204, 21) };
            ds.FillCircle(sx, sy, 2.6f * scale, c);
        }
    }

    private void DrawWorkingOrbit(CanvasDrawingSession ds, float cx, float cy, float radius, float scale)
    {
        float a = (float)(_elapsed * 5.0);
        float orbitR = radius * 0.80f;
        for (int i = 0; i < 3; i++)
        {
            float ang = a + i * (MathF.PI * 2f / 3f);
            ds.FillCircle(cx + MathF.Cos(ang) * orbitR, cy + MathF.Sin(ang) * orbitR, 2.8f * scale, AccentColor);
        }
    }

    private void DrawMusicHeadphones(CanvasDrawingSession ds, float hx, float hy, float hrx, float hry, float scale)
    {
        float pulse = 1f + _smoothedMusicLevel * 0.25f;
        using var band = new CanvasPathBuilder(ds);
        band.BeginFigure(hx - hrx * 0.96f, hy);
        band.AddQuadraticBezier(new Vector2(hx, hy - hry * 1.48f), new Vector2(hx + hrx * 0.96f, hy));
        band.EndFigure(CanvasFigureLoop.Open);
        using var bandGeom = CanvasGeometry.CreatePath(band);
        ds.DrawGeometry(bandGeom, AccentColor, 3.6f * scale, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });

        // Conchas luminosas dos fones pulsando com o grave
        float cupW = 6.5f * scale * pulse;
        float cupH = 14.0f * scale * pulse;
        ds.FillRoundedRectangle(hx - hrx - cupW * 0.35f, hy - cupH * 0.5f, cupW, cupH, 3.5f * scale, 3.5f * scale, EyeColor);
        ds.FillRoundedRectangle(hx + hrx - cupW * 0.65f, hy - cupH * 0.5f, cupW, cupH, 3.5f * scale, 3.5f * scale, EyeColor);
    }

    private void DrawMusicBackgroundEffects(CanvasDrawingSession ds, float cx, float cy, float radius, float scale)
    {
        if (MusicEffectStyle is MascotMusicEffectStyle.PulseRings or MascotMusicEffectStyle.AllEffects)
        {
            for (int i = 0; i < 2; i++)
            {
                float p = (float)((_elapsed * 1.45 + i * 0.5) % 1.0);
                float r = radius * (0.42f + p * 0.54f);
                byte a = (byte)Math.Clamp((1f - p) * (95f + _smoothedMusicLevel * 120f), 0, 220);
                ds.DrawCircle(cx, cy, r, Color.FromArgb(a, AccentColor.R, AccentColor.G, AccentColor.B), (1.8f + _smoothedMusicLevel * 1.5f) * scale);
            }
        }

        if (MusicEffectStyle is MascotMusicEffectStyle.RainbowGlow or MascotMusicEffectStyle.AllEffects)
        {
            Color rainbow = HsvToColor((float)((_elapsed * 140.0) % 360.0), 0.85f, 1.0f, (byte)Math.Clamp(45 + _smoothedMusicLevel * 110, 35, 165));
            ds.DrawCircle(cx, cy, radius * (0.76f + _smoothedMusicLevel * 0.10f), rainbow, 4.5f * scale);
        }
    }

    private void DrawMusicForegroundEffects(CanvasDrawingSession ds, float cx, float cy, float radius, float scale)
    {
        if (MusicEffectStyle is MascotMusicEffectStyle.EqualizerHalo or MascotMusicEffectStyle.AllEffects)
        {
            const int bars = 16;
            float baseR = radius * 0.84f;
            for (int i = 0; i < bars; i++)
            {
                float ang = i * (MathF.PI * 2f / bars) + (float)_elapsed * 0.6f;
                float wave = 0.35f + 0.65f * MathF.Abs(MathF.Sin((float)_elapsed * 8.5f + i * 0.85f));
                float len = (2.8f + _smoothedMusicLevel * 8.5f * wave) * scale;

                float x1 = cx + MathF.Cos(ang) * (baseR - len * 0.4f);
                float y1 = cy + MathF.Sin(ang) * (baseR - len * 0.4f);
                float x2 = cx + MathF.Cos(ang) * (baseR + len * 0.6f);
                float y2 = cy + MathF.Sin(ang) * (baseR + len * 0.6f);

                Color c = (i % 2 == 0) ? EyeColor : CheekColor;
                ds.DrawLine(x1, y1, x2, y2, c, 2.1f * scale, new CanvasStrokeStyle { StartCap = CanvasCapStyle.Round, EndCap = CanvasCapStyle.Round });
            }
        }

        if (MusicEffectStyle is MascotMusicEffectStyle.FloatingNotes or MascotMusicEffectStyle.AllEffects)
        {
            for (int i = 0; i < 3; i++)
            {
                float p = (float)((_elapsed * 0.65 + i * 0.33) % 1.0);
                float side = (i % 2 == 0 ? -1f : 1f);
                float nx = cx + side * radius * (0.48f + 0.16f * MathF.Sin((float)_elapsed * 4f + i));
                float ny = cy + radius * 0.35f - p * radius * 0.85f;
                byte a = (byte)Math.Clamp(MathF.Sin(p * MathF.PI) * 230f, 0, 230);
                Color noteCol = Color.FromArgb(a, i == 1 ? CheekColor.R : EyeColor.R, i == 1 ? CheekColor.G : EyeColor.G, i == 1 ? CheekColor.B : EyeColor.B);

                // Desenha uma nota musical minimalista (haste + cabeça + bandeirola)
                ds.FillEllipse(nx, ny, 3.0f * scale, 2.2f * scale, noteCol);
                ds.DrawLine(nx + 2.4f * scale, ny, nx + 2.4f * scale, ny - 8.5f * scale, noteCol, 1.5f * scale);
                ds.DrawLine(nx + 2.4f * scale, ny - 8.5f * scale, nx + 6.5f * scale, ny - 6.8f * scale, noteCol, 1.5f * scale);
            }
        }
    }

    private void DrawHeartBurst(CanvasDrawingSession ds, float cx, float cy, float radius, float scale)
    {
        for (int i = 0; i < 5; i++)
        {
            float a = (float)(-Math.PI * 0.85 + i * (Math.PI * 0.7 / 4.0));
            float dist = radius * (0.58f + 0.16f * MathF.Sin((float)_elapsed * 9f + i));
            float hx = cx + MathF.Cos(a) * dist;
            float hy = cy + MathF.Sin(a) * dist;
            float s = 3.2f * scale;
            ds.FillCircle(hx - s * 0.45f, hy - s * 0.2f, s * 0.55f, CheekColor);
            ds.FillCircle(hx + s * 0.45f, hy - s * 0.2f, s * 0.55f, CheekColor);
            using var pb = new CanvasPathBuilder(ds);
            pb.BeginFigure(hx - s * 0.95f, hy);
            pb.AddLine(hx, hy + s * 1.1f);
            pb.AddLine(hx + s * 0.95f, hy);
            pb.EndFigure(CanvasFigureLoop.Closed);
            using var g = CanvasGeometry.CreatePath(pb);
            ds.FillGeometry(g, CheekColor);
        }
    }

    private static Color HsvToColor(float hue, float sat, float val, byte alpha)
    {
        float c = val * sat;
        float x = c * (1 - MathF.Abs((hue / 60f) % 2 - 1));
        float m = val - c;
        (float r, float g, float b) = hue switch
        {
            < 60 => (c, x, 0f),
            < 120 => (x, c, 0f),
            < 180 => (0f, c, x),
            < 240 => (0f, x, c),
            < 300 => (x, 0f, c),
            _ => (c, 0f, x)
        };
        return Color.FromArgb(alpha, (byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    private static Color Lighten(Color c, float amount) => Color.FromArgb(
        c.A,
        (byte)Math.Clamp(c.R + (255 - c.R) * amount, 0, 255),
        (byte)Math.Clamp(c.G + (255 - c.G) * amount, 0, 255),
        (byte)Math.Clamp(c.B + (255 - c.B) * amount, 0, 255));

    private static Color Darken(Color c, float factor) => Color.FromArgb(
        c.A,
        (byte)Math.Clamp(c.R * factor, 0, 255),
        (byte)Math.Clamp(c.G * factor, 0, 255),
        (byte)Math.Clamp(c.B * factor, 0, 255));

    private static Color BlendColor(Color a, Color b, float t, byte alpha) => Color.FromArgb(
        alpha,
        (byte)Math.Clamp(a.R + (b.R - a.R) * t, 0, 255),
        (byte)Math.Clamp(a.G + (b.G - a.G) * t, 0, 255),
        (byte)Math.Clamp(a.B + (b.B - a.B) * t, 0, 255));
}


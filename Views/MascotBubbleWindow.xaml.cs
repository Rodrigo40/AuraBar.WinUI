using System.Runtime.InteropServices;
using System.Text;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using AuraBar.WinUI.Services;
using AuraBar.WinUI.Views.Controls;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Windows.Foundation;
using Windows.UI;

namespace AuraBar.WinUI.Views;

/// <summary>
/// Círculo flutuante minimizado da RRZC BAR com Robô Vivo em ULTRA ALTA RESOLUÇÃO:
/// - Janela nativa Win32 WS_EX_LAYERED com alfa por pixel 32-bit (UpdateLayeredWindow + AC_SRC_ALPHA)
/// - Renderização Win2D GPU com 2× Supersampling (4× SSAA + HighQualityCubic downsample):
///   ZERO bordas quadradas, ZERO serrilhado/pixels nas bordas, sombra circular e brilho néon ultra-suaves!
/// - Rastreamento global do mouse (olhos e giro da cabeça 2.5D), reatividade musical e contagem do Timer
/// </summary>
public sealed class MascotBubbleWindow : IDisposable
{
    private const string WndClassName = "RRZCBAR_MascotLayeredOrb_v2";
    private const int HaloPaddingDip = 12;

    private readonly ISettingsService _settings;
    private readonly IWindowManagerService _windowManager;
    private readonly ISystemControlService _systemControl;
    private readonly IThemeService _theme;
    private readonly MascotSoundSynthesizer _sound;
    private readonly MediaControlService _mediaService;
    private readonly TimerService _timerService;
    private readonly DispatcherQueue _dispatcher;

    private readonly MascotCanvasControl _renderer = new();
    private readonly DispatcherQueueTimer _renderTimer;
    private readonly DispatcherQueueTimer _eventWatchTimer;

    private readonly NativeMethods.WndProcDelegate _wndProcDelegate;
    private IntPtr _hwnd;
    private int _winX;
    private int _winY;
    private int _winSizePx;
    private int _haloPx;

    // Recursos GPU/GDI reutilizados (zero alocações por frame!)
    private CanvasDevice? _canvasDevice;
    private CanvasRenderTarget? _ssTarget;
    private CanvasRenderTarget? _finalTarget;
    private IntPtr _memDc;
    private IntPtr _dibBitmap;
    private IntPtr _oldBitmap;
    private IntPtr _dibBitsPtr;
    private byte[]? _pixelBuffer;

    private bool _isVisible;
    private bool _disposed;
    private bool _pointerDown;
    private bool _dragMoved;
    private bool _trackingLeave;
    private NativeMethods.POINT _dragStartCursor;
    private int _dragStartX;
    private int _dragStartY;
    private DateTime _lastClickUtc = DateTime.MinValue;

    // Estado do monitor de eventos reais do Windows
    private bool _prevGlobalMouseDown;
    private uint _lastClipboardSeq;
    private bool _wasCopyDialogOpen;
    private DateTime _lastGlobalClickReactUtc = DateTime.MinValue;
    private DateTime _lastWorkingSoundUtc = DateTime.MinValue;

    public event Action? RestoreRequested;
    public event Action<string?>? OpenSettingsRequested;
    public event Action? ExitRequested;

    public MascotBubbleWindow(
        ISettingsService settings,
        IWindowManagerService windowManager,
        ISystemControlService systemControl,
        IThemeService theme,
        MascotSoundSynthesizer sound,
        MediaControlService mediaService,
        TimerService timerService)
    {
        _settings = settings;
        _windowManager = windowManager;
        _systemControl = systemControl;
        _theme = theme;
        _sound = sound;
        _mediaService = mediaService;
        _timerService = timerService;
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        _wndProcDelegate = WndProc;
        CreateLayeredWindow();
        SyncAppearanceFromSettings();

        _renderTimer = _dispatcher.CreateTimer();
        _renderTimer.Interval = TimeSpan.FromMilliseconds(16); // ~60 FPS suaves
        _renderTimer.Tick += (_, _) => OnRenderTick();

        _eventWatchTimer = _dispatcher.CreateTimer();
        _eventWatchTimer.Interval = TimeSpan.FromMilliseconds(110);
        _eventWatchTimer.Tick += (_, _) => PollWindowsEvents();

        _settings.SettingsChanged += _ => _dispatcher.TryEnqueue(SyncAppearanceFromSettings);
        _timerService.StateChanged += snap => _dispatcher.TryEnqueue(() => SyncTimerState(snap));
        _timerService.TimerFinished += _ => _dispatcher.TryEnqueue(() =>
        {
            if (_isVisible)
                ExecuteAction(MascotReactionAction.Celebrate, MascotSoundKind.Celebrate, 2.2f);
        });
        SyncTimerState(_timerService.Current);
    }

    private void CreateLayeredWindow()
    {
        IntPtr hInst = NativeMethods.GetModuleHandleW(null);
        var wc = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            style = NativeMethods.CS_DBLCLKS,
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
            hInstance = hInst,
            hCursor = NativeMethods.LoadCursorW(IntPtr.Zero, NativeMethods.IDC_HAND),
            lpszClassName = WndClassName
        };
        NativeMethods.RegisterClassExW(ref wc);

        uint exStyle = (uint)(NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW);
        uint style = unchecked((uint)NativeMethods.WS_POPUP);

        _hwnd = NativeMethods.CreateWindowExW(
            exStyle, WndClassName, "RRZC BAR", style,
            0, 0, 148, 148,
            IntPtr.Zero, IntPtr.Zero, hInst, IntPtr.Zero);
    }

    private void EnsureSurfaces(int sizePx)
    {
        sizePx = Math.Clamp(sizePx, 96, 480);
        if (_winSizePx == sizePx && _ssTarget != null && _finalTarget != null && _dibBitmap != IntPtr.Zero)
            return;

        ReleaseSurfaces();
        _winSizePx = sizePx;

        _canvasDevice ??= CanvasDevice.GetSharedDevice();
        // 2× Supersampling GPU (4× SSAA) -> downsampling cúbico de altíssima qualidade!
        _ssTarget = new CanvasRenderTarget(_canvasDevice, sizePx * 2f, sizePx * 2f, 96f);
        _finalTarget = new CanvasRenderTarget(_canvasDevice, sizePx, sizePx, 96f);

        IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
        try
        {
            _memDc = NativeMethods.CreateCompatibleDC(screenDc);
            var bmi = new NativeMethods.BITMAPINFO
            {
                bmiHeader = new NativeMethods.BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                    biWidth = sizePx,
                    biHeight = -sizePx, // Top-down 32-bit premultiplied BGRA
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = NativeMethods.BI_RGB
                }
            };
            _dibBitmap = NativeMethods.CreateDIBSection(_memDc, ref bmi, NativeMethods.DIB_RGB_COLORS, out _dibBitsPtr, IntPtr.Zero, 0);
            _oldBitmap = NativeMethods.SelectObject(_memDc, _dibBitmap);
        }
        finally
        {
            NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }

        _pixelBuffer = new byte[sizePx * sizePx * 4];
    }

    private void ReleaseSurfaces()
    {
        if (_oldBitmap != IntPtr.Zero && _memDc != IntPtr.Zero)
            NativeMethods.SelectObject(_memDc, _oldBitmap);
        if (_dibBitmap != IntPtr.Zero)
            NativeMethods.DeleteObject(_dibBitmap);
        if (_memDc != IntPtr.Zero)
            NativeMethods.DeleteDC(_memDc);

        _oldBitmap = IntPtr.Zero;
        _dibBitmap = IntPtr.Zero;
        _memDc = IntPtr.Zero;
        _dibBitsPtr = IntPtr.Zero;

        _ssTarget?.Dispose();
        _finalTarget?.Dispose();
        _ssTarget = null;
        _finalTarget = null;
    }

    private void SyncTimerState(TimerStateSnapshot snap)
    {
        bool showOnRobot = _settings.Current.MascotShowTimerCountdown && (snap.IsRunning || snap.IsPaused);
        _renderer.TimerActive = showOnRobot;
        _renderer.TimerDisplayText = snap.FormattedText;
        _renderer.TimerProgress = snap.Progress;
        _renderer.TimerIsFinalCountdown = snap.IsFinalCountdown;
    }

    public void SyncAppearanceFromSettings()
    {
        if (_disposed) return;
        var cfg = _settings.Current;

        _renderer.FaceStyle = cfg.MascotFaceStyle;
        _renderer.IdleAnimation = cfg.MascotIdleAnimation;
        _renderer.FollowMouse = cfg.MascotFollowMouse;
        _renderer.BlinkEnabled = cfg.MascotBlinkEnabled;
        _renderer.NeonRingEnabled = cfg.MascotNeonRingEnabled;
        _renderer.GlowIntensity = cfg.MascotGlowIntensity;
        _renderer.GlassSheenOpacity = cfg.MascotGlassSheenOpacity;
        _renderer.RingThickness = cfg.MascotRingThickness;
        _renderer.RingOpacity = cfg.MascotRingOpacity;
        _renderer.InnerRimOpacity = cfg.MascotInnerRimOpacity;
        _renderer.ShadowEnabled = cfg.MascotShadowEnabled;
        _renderer.ShadowOpacity = cfg.MascotShadowOpacity;
        _renderer.ShadowSpread = cfg.MascotShadowSpread;

        _renderer.BodyColor = _theme.ParseColor(cfg.MascotBodyColorHex, Color.FromArgb(255, 226, 232, 240));
        _renderer.VisorColor = _theme.ParseColor(cfg.MascotVisorColorHex, Color.FromArgb(255, 15, 23, 42));
        _renderer.EyeColor = _theme.ParseColor(cfg.MascotEyeColorHex, Color.FromArgb(255, 0, 229, 255));
        _renderer.AccentColor = _theme.ParseColor(cfg.MascotAccentColorHex, Color.FromArgb(255, 168, 85, 247));
        _renderer.CheekColor = _theme.ParseColor(cfg.MascotCheekColorHex, Color.FromArgb(255, 236, 72, 153));

        _renderer.ReactToMusic = cfg.MascotReactToMusic;
        _renderer.MusicMotionStyle = cfg.MascotMusicMotion;
        _renderer.MusicEffectStyle = cfg.MascotMusicEffect;
        _renderer.MusicSensitivity = cfg.MascotMusicSensitivity;
        _renderer.MusicHeadphonesEnabled = cfg.MascotMusicHeadphones;

        uint dpi = _hwnd != IntPtr.Zero ? NativeMethods.GetDpiForWindow(_hwnd) : 96u;
        double scale = dpi > 0 ? dpi / 96.0 : 1.0;
        double dynamicHaloDip = HaloPaddingDip * Math.Clamp(cfg.MascotShadowSpread, 0.5, 1.8);
        _haloPx = (int)Math.Round(dynamicHaloDip * scale);
        int diamPx = (int)Math.Round(Math.Clamp(cfg.MascotDiameter, 92, 170) * scale);
        EnsureSurfaces(diamPx + _haloPx * 2);

        if (_isVisible)
            RenderAndPresent();
    }

    public void ShowBubble()
    {
        if (_disposed || _hwnd == IntPtr.Zero) return;
        SyncAppearanceFromSettings();
        PositionBubble();

        _lastClipboardSeq = NativeMethods.GetClipboardSequenceNumber();
        _wasCopyDialogOpen = IsCopyProgressWindowVisible();
        _prevGlobalMouseDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0;

        RenderAndPresent();
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_SHOWNOACTIVATE);
        NativeMethods.SetWindowPos(
            _hwnd, NativeMethods.HWND_TOPMOST,
            _winX, _winY, _winSizePx, _winSizePx,
            NativeMethods.SWP_NOACTIVATE);

        if (!_isVisible)
        {
            _isVisible = true;
            _renderTimer.Start();
            _eventWatchTimer.Start();
        }

        ExecuteAction(MascotReactionAction.HappyJump, MascotSoundKind.Greet);
    }

    public void HideBubble()
    {
        if (_isVisible)
        {
            _isVisible = false;
            _renderTimer.Stop();
            _eventWatchTimer.Stop();
            _renderer.IsWorkingLoop = false;
        }

        if (_hwnd != IntPtr.Zero)
            NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
    }

    public void NotifyUsbEvent(bool connected)
    {
        if (!_isVisible || _disposed) return;
        _dispatcher.TryEnqueue(() =>
        {
            _renderer.TriggerReaction(connected ? MascotReactionAction.HappyJump : MascotReactionAction.CuriousPeek, 1.4f);
        });
    }

    public void Close() => Dispose();

    private void PositionBubble()
    {
        var monitors = _windowManager.GetMonitors();
        var mon = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];

        int x, y;
        if (_settings.Current.MascotX >= 0 && _settings.Current.MascotY >= 0)
        {
            x = (int)Math.Round(_settings.Current.MascotX);
            y = (int)Math.Round(_settings.Current.MascotY);
        }
        else
        {
            x = mon.WorkX + mon.WorkWidth - _winSizePx - 24;
            y = mon.WorkY + 24;
        }

        _winX = Math.Clamp(x, mon.WorkX - _haloPx + 4, Math.Max(mon.WorkX, mon.WorkX + mon.WorkWidth - _winSizePx + _haloPx - 4));
        _winY = Math.Clamp(y, mon.WorkY - _haloPx + 4, Math.Max(mon.WorkY, mon.WorkY + mon.WorkHeight - _winSizePx + _haloPx - 4));
    }

    private void OnRenderTick()
    {
        if (!_isVisible || _disposed) return;
        var cfg = _settings.Current;

        if (cfg.MascotFollowMouse && NativeMethods.GetCursorPos(out var cursor))
        {
            float centerX = _winX + _winSizePx * 0.5f;
            float centerY = _winY + _winSizePx * 0.5f;

            _renderer.TargetLookX = (float)Math.Tanh((cursor.X - centerX) / 230.0);
            _renderer.TargetLookY = (float)Math.Tanh((cursor.Y - centerY) / 210.0);
        }

        if (cfg.MascotReactToMusic)
        {
            float peak = _systemControl.ReadAudioPeakLevel();
            bool playing = _mediaService.Current.IsPlaying || peak > 0.035f;
            _renderer.IsMusicActive = playing;
            _renderer.MusicAudioLevel = peak;
        }
        else
        {
            _renderer.IsMusicActive = false;
            _renderer.MusicAudioLevel = 0f;
        }

        _renderer.StepAnimation(1f / 60f);
        RenderAndPresent();
    }

    private void RenderAndPresent()
    {
        if (_hwnd == IntPtr.Zero || _ssTarget == null || _finalTarget == null || _dibBitsPtr == IntPtr.Zero || _memDc == IntPtr.Zero)
            return;

        try
        {
            float ssSize = _winSizePx * 2f;

            // 1. Renderiza cena em 2× Supersampling (4× mais pixels) com alfa verdadeiro
            using (var ds = _ssTarget.CreateDrawingSession())
            {
                ds.Clear(Color.FromArgb(0, 0, 0, 0));
                _renderer.DrawScene(ds, _ssTarget, ssSize, ssSize, outerPadding: _haloPx * 2f);
            }

            // 2. Downsample cúbico de alta qualidade (bordas fotográficas ultra-suaves!)
            using (var dsFinal = _finalTarget.CreateDrawingSession())
            {
                dsFinal.Clear(Color.FromArgb(0, 0, 0, 0));
                dsFinal.DrawImage(
                    _ssTarget,
                    new Rect(0, 0, _winSizePx, _winSizePx),
                    new Rect(0, 0, ssSize, ssSize),
                    1.0f,
                    CanvasImageInterpolation.HighQualityCubic);
            }

            // 3. Transfere pixels premultiplied BGRA diretamente para a DIBSection e apresenta via UpdateLayeredWindow
            byte[] pixels = _finalTarget.GetPixelBytes();
            Marshal.Copy(pixels, 0, _dibBitsPtr, pixels.Length);

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            try
            {
                var dstPt = new NativeMethods.POINT { X = _winX, Y = _winY };
                var srcPt = new NativeMethods.POINT { X = 0, Y = 0 };
                var sz = new NativeMethods.SIZE { cx = _winSizePx, cy = _winSizePx };
                var blend = new NativeMethods.BLENDFUNCTION
                {
                    BlendOp = NativeMethods.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = NativeMethods.AC_SRC_ALPHA
                };

                NativeMethods.UpdateLayeredWindow(
                    _hwnd, screenDc, ref dstPt, ref sz, _memDc, ref srcPt, 0, ref blend, NativeMethods.ULW_ALPHA);
            }
            finally
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
        catch
        {
            // Se o dispositivo GPU resetar (TDR), recria na próxima rodada
            _canvasDevice = null;
            ReleaseSurfaces();
        }
    }

    #region Win32 WndProc (Arraste instantâneo, Clique, Duplo Clique, Hover & Menu Nativo)

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        switch (msg)
        {
            case NativeMethods.WM_LBUTTONDOWN:
                _pointerDown = true;
                _dragMoved = false;
                NativeMethods.GetCursorPos(out _dragStartCursor);
                _dragStartX = _winX;
                _dragStartY = _winY;
                NativeMethods.SetCapture(hWnd);
                return IntPtr.Zero;

            case NativeMethods.WM_MOUSEMOVE:
                if (!_trackingLeave)
                {
                    _trackingLeave = true;
                    _renderer.IsHovered = true;
                    var tme = new NativeMethods.TRACKMOUSEEVENT
                    {
                        cbSize = (uint)Marshal.SizeOf<NativeMethods.TRACKMOUSEEVENT>(),
                        dwFlags = NativeMethods.TME_LEAVE,
                        hwndTrack = hWnd
                    };
                    NativeMethods.TrackMouseEvent(ref tme);
                }

                if (_pointerDown && NativeMethods.GetCursorPos(out var cur))
                {
                    int dx = cur.X - _dragStartCursor.X;
                    int dy = cur.Y - _dragStartCursor.Y;
                    if (!_dragMoved && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
                        _dragMoved = true;

                    if (_dragMoved)
                    {
                        _winX = _dragStartX + dx;
                        _winY = _dragStartY + dy;
                        NativeMethods.SetWindowPos(
                            _hwnd, NativeMethods.HWND_TOPMOST,
                            _winX, _winY, 0, 0,
                            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    }
                }
                return IntPtr.Zero;

            case NativeMethods.WM_MOUSELEAVE:
                _trackingLeave = false;
                _renderer.IsHovered = false;
                return IntPtr.Zero;

            case NativeMethods.WM_LBUTTONUP:
                if (_pointerDown)
                {
                    _pointerDown = false;
                    NativeMethods.ReleaseCapture();
                    FinishClickOrDrag(wasClick: !_dragMoved);
                }
                return IntPtr.Zero;

            case NativeMethods.WM_CAPTURECHANGED:
                if (_pointerDown)
                {
                    _pointerDown = false;
                    FinishClickOrDrag(wasClick: false);
                }
                return IntPtr.Zero;

            case NativeMethods.WM_LBUTTONDBLCLK:
                _pointerDown = false;
                _lastClickUtc = DateTime.MinValue;
                _sound.Play(MascotSoundKind.Restore, _settings.Current.MascotSoundEnabled, _settings.Current.MascotSoundPack);
                RestoreRequested?.Invoke();
                return IntPtr.Zero;

            case NativeMethods.WM_RBUTTONUP:
                ShowNativeContextMenu();
                return IntPtr.Zero;
        }

        return NativeMethods.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void FinishClickOrDrag(bool wasClick)
    {
        if (_dragMoved)
        {
            _settings.Update(cfg =>
            {
                cfg.MascotX = _winX;
                cfg.MascotY = _winY;
            }, notify: false);
            return;
        }

        if (!wasClick) return;

        var now = DateTime.UtcNow;
        if ((now - _lastClickUtc).TotalMilliseconds <= 340)
        {
            _lastClickUtc = DateTime.MinValue;
            _sound.Play(MascotSoundKind.Restore, _settings.Current.MascotSoundEnabled, _settings.Current.MascotSoundPack);
            RestoreRequested?.Invoke();
            return;
        }

        _lastClickUtc = now;
        var action = _settings.Current.MascotReactOnMouseClick
            ? _settings.Current.MascotMouseClickAction
            : MascotReactionAction.HappyJump;
        ExecuteAction(action == MascotReactionAction.None ? MascotReactionAction.HappyJump : action, MascotSoundKind.Chirp);
    }

    private void ShowNativeContextMenu()
    {
        IntPtr hMenu = NativeMethods.CreatePopupMenu();
        if (hMenu == IntPtr.Zero) return;

        try
        {
            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 1, "Restaurar RRZC BAR");
            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 2, "Interagir / Emitir Som");
            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING | (_settings.Current.MascotSoundEnabled ? NativeMethods.MF_CHECKED : 0u), 3, "Sons do Robô");
            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 4, "Configurar Robô Minimizado...");

            if (_mediaService.Current.IsPlaying)
            {
                NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_SEPARATOR, 0, null);
                NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING | NativeMethods.MF_GRAYED, 0, $"🎵 {_mediaService.Current.Title}");
                NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 5, "Pausar / Retomar Mídia");
                NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 6, "Próxima Faixa");
                NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 7, "Faixa Anterior");
            }

            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 8, "Configurações da RRZC BAR...");
            NativeMethods.AppendMenuW(hMenu, NativeMethods.MF_STRING, 9, "Encerrar RRZC BAR");

            NativeMethods.GetCursorPos(out var pt);
            NativeMethods.SetForegroundWindow(_hwnd);
            int cmd = NativeMethods.TrackPopupMenuEx(hMenu, NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD, pt.X, pt.Y, _hwnd, IntPtr.Zero);

            switch (cmd)
            {
                case 1:
                    _sound.Play(MascotSoundKind.Restore, _settings.Current.MascotSoundEnabled, _settings.Current.MascotSoundPack);
                    RestoreRequested?.Invoke();
                    break;
                case 2:
                    ExecuteAction(MascotReactionAction.Celebrate, MascotSoundKind.Giggle);
                    break;
                case 3:
                    _settings.Update(cfg => cfg.MascotSoundEnabled = !cfg.MascotSoundEnabled, notify: false);
                    break;
                case 4:
                    OpenSettingsRequested?.Invoke("Mascot");
                    break;
                case 5:
                    _ = _mediaService.TogglePlayPauseAsync();
                    break;
                case 6:
                    _ = _mediaService.NextTrackAsync();
                    break;
                case 7:
                    _ = _mediaService.PreviousTrackAsync();
                    break;
                case 8:
                    OpenSettingsRequested?.Invoke(null);
                    break;
                case 9:
                    ExitRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(hMenu);
        }
    }

    #endregion

    #region Monitor Real de Eventos do Windows

    private void PollWindowsEvents()
    {
        if (!_isVisible) return;
        var cfg = _settings.Current;

        bool copyOpen = IsCopyProgressWindowVisible();
        if (copyOpen)
        {
            if (cfg.MascotReactOnFileCopying && cfg.MascotFileCopyingAction != MascotReactionAction.None)
            {
                _renderer.IsWorkingLoop = cfg.MascotFileCopyingAction == MascotReactionAction.BusyWorking;
                if (!_wasCopyDialogOpen || (DateTime.UtcNow - _lastWorkingSoundUtc).TotalSeconds > 3.5)
                {
                    _lastWorkingSoundUtc = DateTime.UtcNow;
                    ExecuteAction(cfg.MascotFileCopyingAction, MascotSoundKind.Working, durationSec: 1.5f);
                }
            }
        }
        else
        {
            _renderer.IsWorkingLoop = false;
            if (_wasCopyDialogOpen && cfg.MascotReactOnCopyFinished && cfg.MascotCopyFinishedAction != MascotReactionAction.None)
                ExecuteAction(cfg.MascotCopyFinishedAction, MascotSoundKind.Celebrate, durationSec: 1.8f);
        }
        _wasCopyDialogOpen = copyOpen;

        uint clipSeq = NativeMethods.GetClipboardSequenceNumber();
        if (clipSeq != _lastClipboardSeq)
        {
            _lastClipboardSeq = clipSeq;
            if (cfg.MascotReactOnFileSelected &&
                cfg.MascotFileSelectedAction != MascotReactionAction.None &&
                NativeMethods.IsClipboardFormatAvailable(NativeMethods.CF_HDROP))
            {
                ExecuteAction(cfg.MascotFileSelectedAction, MascotSoundKind.FileSelect, durationSec: 1.2f);
            }
        }

        bool mouseDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LBUTTON) & 0x8000) != 0;
        if (mouseDown && !_prevGlobalMouseDown && !_pointerDown)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastGlobalClickReactUtc).TotalMilliseconds > 450)
            {
                _lastGlobalClickReactUtc = now;
                if (cfg.MascotReactOnFileSelected &&
                    cfg.MascotFileSelectedAction != MascotReactionAction.None &&
                    IsForegroundFileExplorer())
                {
                    ExecuteAction(cfg.MascotFileSelectedAction, MascotSoundKind.FileSelect, durationSec: 1.0f);
                }
                else if (cfg.MascotReactOnMouseClick &&
                         cfg.MascotMouseClickAction != MascotReactionAction.None)
                {
                    ExecuteAction(cfg.MascotMouseClickAction, MascotSoundKind.Chirp, durationSec: 0.9f);
                }
            }
        }
        _prevGlobalMouseDown = mouseDown;
    }

    private static bool IsCopyProgressWindowVisible()
    {
        try
        {
            IntPtr h = NativeMethods.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "OperationStatusWindow", null);
            return h != IntPtr.Zero && NativeMethods.IsWindowVisible(h);
        }
        catch { return false; }
    }

    private static bool IsForegroundFileExplorer()
    {
        try
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var sb = new StringBuilder(64);
            int len = NativeMethods.GetClassName(fg, sb, sb.Capacity);
            if (len <= 0) return false;
            string cls = sb.ToString();
            return cls.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
                   cls.Equals("ExploreWClass", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private void ExecuteAction(MascotReactionAction action, MascotSoundKind defaultSound, float durationSec = 1.2f)
    {
        if (action == MascotReactionAction.None) return;

        if (action != MascotReactionAction.SoundOnly)
            _renderer.TriggerReaction(action, durationSec);

        var sound = action switch
        {
            MascotReactionAction.Celebrate => MascotSoundKind.Celebrate,
            MascotReactionAction.CuriousPeek => MascotSoundKind.Curious,
            MascotReactionAction.BusyWorking => MascotSoundKind.Working,
            MascotReactionAction.WinkChirp => MascotSoundKind.Giggle,
            _ => defaultSound
        };
        _sound.Play(sound, _settings.Current.MascotSoundEnabled, _settings.Current.MascotSoundPack);
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        HideBubble();
        ReleaseSurfaces();
        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}

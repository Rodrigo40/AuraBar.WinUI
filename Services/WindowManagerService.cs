using System.Runtime.InteropServices;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Gerencia janelas WinUI 3 via Win32 Interop (user32/dwmapi/shell32) e AppWindow:
/// - Remove borda e barra de título nativa
/// - Aplica DesktopAcrylic / Mica / Liquid Glass + DWM Rounded Corners
/// - Suporta múltiplos monitores (DisplayArea) e Per-Monitor DPI Scaling
/// - Posicionamento ancorado (Topo, Base, Esquerda, Direita) ou Flutuante X/Y com arraste suave
/// - Registro opcional como Windows AppBar (SHAppBarMessage) e Auto-Hide inteligente
/// </summary>
public sealed class WindowManagerService : IWindowManagerService
{
    private Window? _mainWindow;
    private AppWindow? _mainAppWindow;
    private IntPtr _mainHwnd;

    private bool _appBarRegistered;
    private uint _appBarCallbackMsg;
    private bool _isDragging;
    private NativeMethods.POINT _dragStartCursor;
    private PointInt32 _dragStartWindowPos;

    private RectInt32 _lastVisibleRect;
    private IReadOnlyList<MonitorDescriptor>? _cachedMonitors;
    private DateTime _monitorsCacheUtc = DateTime.MinValue;

    public IntPtr MainHwnd => _mainHwnd;

    public double CurrentDpiScale
    {
        get
        {
            if (_mainHwnd == IntPtr.Zero) return 1.0;
            uint dpi = NativeMethods.GetDpiForWindow(_mainHwnd);
            return dpi > 0 ? dpi / 96.0 : 1.0;
        }
    }

    public void InitializeMainWindow(Window window)
    {
        _mainWindow = window;
        _mainHwnd = WindowNative.GetWindowHandle(window);
        var windowId = Win32Interop.GetWindowIdFromWindow(_mainHwnd);
        _mainAppWindow = AppWindow.GetFromWindowId(windowId);

        ConfigureFramelessWindow(_mainHwnd, _mainAppWindow, alwaysOnTop: true, hideFromTaskbar: true);

        string icoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "rrzc-bar.ico");
        if (File.Exists(icoPath))
            _mainAppWindow.SetIcon(icoPath);
    }

    public void ConfigurePopupWindow(Window window, int widthDip, int heightDip, bool alwaysOnTop = true)
    {
        IntPtr hwnd = WindowNative.GetWindowHandle(window);
        var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
        var appWindow = AppWindow.GetFromWindowId(windowId);

        ConfigureFramelessWindow(hwnd, appWindow, alwaysOnTop, hideFromTaskbar: true);

        double scale = GetDpiScaleForWindow(hwnd);
        appWindow.Resize(new SizeInt32(
            (int)Math.Round(widthDip * scale),
            (int)Math.Round(heightDip * scale)));
    }

    private static void ConfigureFramelessWindow(IntPtr hwnd, AppWindow appWindow, bool alwaysOnTop, bool hideFromTaskbar)
    {
        // 1. Remove title bar e borda nativa via OverlappedPresenter (WinUI 3 AppWindow API)
        if (appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = alwaysOnTop;
        }

        if (hideFromTaskbar)
        {
            appWindow.IsShownInSwitchers = false;
        }

        // 2. Win32 Styles: garante WS_POPUP limpo sem WS_CAPTION / WS_THICKFRAME e ToolWindow
        nint style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE);
        style &= ~(NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME | NativeMethods.WS_MINIMIZEBOX |
                   NativeMethods.WS_MAXIMIZEBOX | NativeMethods.WS_SYSMENU | NativeMethods.WS_BORDER |
                   NativeMethods.WS_DLGFRAME);
        style |= NativeMethods.WS_POPUP;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE, style);

        if (hideFromTaskbar)
        {
            nint exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle = (exStyle | NativeMethods.WS_EX_TOOLWINDOW) & ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
        }

        // 3. DWM: cantos arredondados nativos do Windows 11, remove borda cinza padrão e estende glass
        int cornerPref = NativeMethods.DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

        uint borderNone = NativeMethods.DWMWA_COLOR_NONE;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref borderNone, sizeof(uint));

        var margins = new NativeMethods.MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        NativeMethods.DwmExtendFrameIntoClientArea(hwnd, ref margins);

        NativeMethods.SetWindowPos(
            hwnd,
            alwaysOnTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_NOACTIVATE);
    }

    public void ApplyBackdrop(Window window, BackdropKind backdrop, bool isLightTheme)
    {
        IntPtr hwnd = WindowNative.GetWindowHandle(window);
        int darkMode = isLightTheme ? 0 : 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

        try
        {
            window.SystemBackdrop = backdrop switch
            {
                BackdropKind.Mica when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.Base },
                BackdropKind.MicaAlt when MicaController.IsSupported() => new MicaBackdrop { Kind = MicaKind.BaseAlt },
                BackdropKind.DesktopAcrylic when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
                BackdropKind.LiquidGlass when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
                _ => DesktopAcrylicController.IsSupported() ? new DesktopAcrylicBackdrop() : null
            };
        }
        catch
        {
            // Fallback seguro caso o SO não suporte o backdrop solicitado
        }
    }

    public void ApplyBarLayout(AppSettings settings)
    {
        if (_mainAppWindow == null || _mainHwnd == IntPtr.Zero) return;

        if (_mainAppWindow.Presenter is OverlappedPresenter presenter)
            presenter.IsAlwaysOnTop = settings.AlwaysOnTop;

        NativeMethods.SetWindowPos(
            _mainHwnd,
            settings.AlwaysOnTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);

        // Aplica opacidade real da janela via Layered Window opcional se < 1.0
        var monitor = GetTargetMonitor(settings.MonitorIndex);
        double scale = CurrentDpiScale;

        int marginPx = (int)Math.Round(settings.EdgeMargin * scale);
        bool isStackedMarquee = settings.ShowMarquee && !settings.MarqueeOnlyMode &&
                                settings.Position is not (DockEdge.Left or DockEdge.Right) &&
                                settings.MarqueePlacement is MarqueePlacement.TopBand or MarqueePlacement.BottomBand;
        double baseThicknessDip = Math.Clamp(settings.BarThickness, 38, 86) + (isStackedMarquee ? 32.0 : 0.0);
        int thicknessPx = (int)Math.Round(baseThicknessDip * scale);
        double ratio = Math.Clamp(settings.BarLengthRatio, 0.45, 1.0);

        // Expansão automática do comprimento conforme a quantidade de apps fixados (até o limite do monitor)
        int maxWorkSpan = settings.Position is DockEdge.Left or DockEdge.Right
            ? Math.Max(360, monitor.WorkHeight - marginPx * 2)
            : Math.Max(620, monitor.WorkWidth - marginPx * 2);

        int desiredSpanPx = (int)Math.Round(maxWorkSpan * ratio);
        if (settings.AutoExpandBarForApps && !settings.MarqueeOnlyMode && settings.ShowDock)
        {
            int visibleBarAppsCount = settings.CollapseAppsToDrawer
                ? 0
                : settings.PinnedApps.Count(a => a.ShowOnBar);
            int visibleAppsCap = Math.Clamp(settings.MaxVisibleDockApps, 3, 24);
            int appsToFit = Math.Min(visibleBarAppsCount, visibleAppsCap);
            bool hasOverflowArrows = visibleBarAppsCount > visibleAppsCap;
            double strideDip = Math.Clamp(settings.BaseIconSize, 24, 48) + 14.0;
            double neededDip = settings.Position is DockEdge.Left or DockEdge.Right
                ? 390.0 + appsToFit * strideDip + (hasOverflowArrows ? 92.0 : 0.0)
                : 620.0 + appsToFit * strideDip + (settings.ShowMarquee && !isStackedMarquee ? 180.0 : 0.0) + (hasOverflowArrows ? 92.0 : 0.0);

            int autoSpanPx = (int)Math.Round(neededDip * scale);
            desiredSpanPx = Math.Clamp(Math.Max(desiredSpanPx, autoSpanPx), (int)(560 * scale), maxWorkSpan);
        }

        RectInt32 targetRect;

        switch (settings.Position)
        {
            case DockEdge.Top:
            {
                int width = Math.Clamp(desiredSpanPx, (int)(560 * scale), maxWorkSpan);
                int x = monitor.WorkX + (monitor.WorkWidth - width) / 2;
                int y = monitor.WorkY + (settings.ReserveAppBarSpace ? 0 : marginPx);
                targetRect = new RectInt32(x, y, width, thicknessPx);
                break;
            }
            case DockEdge.Bottom:
            {
                int width = Math.Clamp(desiredSpanPx, (int)(560 * scale), maxWorkSpan);
                int x = monitor.WorkX + (monitor.WorkWidth - width) / 2;
                int y = monitor.WorkY + monitor.WorkHeight - thicknessPx - (settings.ReserveAppBarSpace ? 0 : marginPx);
                targetRect = new RectInt32(x, y, width, thicknessPx);
                break;
            }
            case DockEdge.Left:
            {
                int sideWidth = (int)Math.Round(Math.Clamp(settings.BarThickness + 16, 68, 96) * scale);
                int height = Math.Clamp(desiredSpanPx, (int)(420 * scale), maxWorkSpan);
                int x = monitor.WorkX + (settings.ReserveAppBarSpace ? 0 : marginPx);
                int y = monitor.WorkY + (monitor.WorkHeight - height) / 2;
                targetRect = new RectInt32(x, y, sideWidth, height);
                break;
            }
            case DockEdge.Right:
            {
                int sideWidth = (int)Math.Round(Math.Clamp(settings.BarThickness + 16, 68, 96) * scale);
                int height = Math.Clamp(desiredSpanPx, (int)(420 * scale), maxWorkSpan);
                int x = monitor.WorkX + monitor.WorkWidth - sideWidth - (settings.ReserveAppBarSpace ? 0 : marginPx);
                int y = monitor.WorkY + (monitor.WorkHeight - height) / 2;
                targetRect = new RectInt32(x, y, sideWidth, height);
                break;
            }
            default: // Floating X/Y livre
            {
                int width = Math.Clamp(desiredSpanPx, (int)(560 * scale), maxWorkSpan);
                int x = (int)Math.Round(settings.FloatingX);
                int y = (int)Math.Round(settings.FloatingY);
                targetRect = new RectInt32(x, y, width, thicknessPx);
                break;
            }
        }

        _lastVisibleRect = targetRect;
        _mainAppWindow.MoveAndResize(targetRect);

        // AppBar (reserva de área) somente em modos ancorados sem AutoHide
        if (settings.ReserveAppBarSpace && !settings.AutoHide && settings.Position != DockEdge.Floating)
            RegisterOrUpdateAppBar(settings);
        else
            UnregisterAppBar();
    }

    public bool IsForegroundAppMaximizedOnBarMonitor(AppSettings settings)
    {
        if (_mainHwnd == IntPtr.Zero) return false;
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _mainHwnd || !NativeMethods.IsWindowVisible(fg))
            return false;

        // Ignora janelas do próprio processo RRZC BAR (Configurações, Timer, Central de Ações, Gaveta, etc.)
        NativeMethods.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == (uint)Environment.ProcessId)
            return false;

        // Ignora Área de Trabalho e Barra de Tarefas do Windows
        var sb = new System.Text.StringBuilder(128);
        NativeMethods.GetClassName(fg, sb, sb.Capacity);
        string cls = sb.ToString();
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TaskListThumbnailWnd")
            return false;

        if (!NativeMethods.GetWindowRect(fg, out var r))
            return false;

        int winW = r.Right - r.Left;
        int winH = r.Bottom - r.Top;
        if (winW <= 0 || winH <= 0) return false;

        var monitor = GetTargetMonitor(settings.MonitorIndex);
        int cx = r.Left + winW / 2;
        int cy = r.Top + winH / 2;
        bool onSameMonitor = cx >= monitor.WorkX - 40 && cx <= monitor.WorkX + monitor.WorkWidth + 40 &&
                             cy >= monitor.WorkY - 40 && cy <= monitor.WorkY + monitor.WorkHeight + 40;
        if (!onSameMonitor)
            return false;

        // Maximizada (WS_MAXIMIZE / IsZoomed) OU Tela Cheia / Borderless (cobre >= 96% da área do monitor)
        if (NativeMethods.IsZoomed(fg))
            return true;

        bool coversFullscreen = winW >= monitor.WorkWidth * 0.96 && winH >= monitor.WorkHeight * 0.96;
        return coversFullscreen;
    }

    public bool IsCursorAtBarEdge(AppSettings settings)
    {
        if (!NativeMethods.GetCursorPos(out var pt)) return false;
        var monitor = GetTargetMonitor(settings.MonitorIndex);

        if (pt.X < monitor.WorkX - 10 || pt.X > monitor.WorkX + monitor.WorkWidth + 10 ||
            pt.Y < monitor.WorkY - 10 || pt.Y > monitor.WorkY + monitor.WorkHeight + 10)
            return false;

        int edgePx = Math.Max(4, (int)Math.Round(4 * CurrentDpiScale));
        return settings.Position switch
        {
            DockEdge.Bottom => pt.Y >= monitor.WorkY + monitor.WorkHeight - edgePx,
            DockEdge.Left => pt.X <= monitor.WorkX + edgePx,
            DockEdge.Right => pt.X >= monitor.WorkX + monitor.WorkWidth - edgePx,
            _ => pt.Y <= monitor.WorkY + edgePx
        };
    }

    public void SetBarMaximizedHidden(bool hidden, AppSettings settings)
    {
        if (_mainHwnd == IntPtr.Zero) return;
        if (hidden)
        {
            NativeMethods.ShowWindow(_mainHwnd, NativeMethods.SW_HIDE);
        }
        else
        {
            NativeMethods.ShowWindow(_mainHwnd, NativeMethods.SW_SHOWNOACTIVATE);
            NativeMethods.SetWindowPos(
                _mainHwnd,
                settings.AlwaysOnTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
                0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
    }

    public void SetAutoHidden(bool hidden, AppSettings settings)
    {
        if (_mainAppWindow == null || _lastVisibleRect.Width <= 0) return;

        var monitor = GetTargetMonitor(settings.MonitorIndex);
        int peekPx = Math.Max(4, (int)Math.Round(5 * CurrentDpiScale));

        if (!hidden)
        {
            _mainAppWindow.Move(new PointInt32(_lastVisibleRect.X, _lastVisibleRect.Y));
            return;
        }

        PointInt32 hiddenPos = settings.Position switch
        {
            DockEdge.Top => new(_lastVisibleRect.X, monitor.Y - _lastVisibleRect.Height + peekPx),
            DockEdge.Bottom => new(_lastVisibleRect.X, monitor.Y + monitor.Height - peekPx),
            DockEdge.Left => new(monitor.X - _lastVisibleRect.Width + peekPx, _lastVisibleRect.Y),
            DockEdge.Right => new(monitor.X + monitor.Width - peekPx, _lastVisibleRect.Y),
            _ => new(_lastVisibleRect.X, monitor.Y - _lastVisibleRect.Height + peekPx)
        };

        _mainAppWindow.Move(hiddenPos);
    }

    public void PositionPopupNearMainBar(Window popupWindow, int popupWidthDip, int popupHeightDip)
    {
        if (_mainAppWindow == null) return;

        IntPtr popupHwnd = WindowNative.GetWindowHandle(popupWindow);
        var popupAppWindow = AppWindow.GetFromWindowId(Win32Interop.GetWindowIdFromWindow(popupHwnd));
        double scale = GetDpiScaleForWindow(popupHwnd);

        int pw = (int)Math.Round(popupWidthDip * scale);
        int ph = (int)Math.Round(popupHeightDip * scale);
        int gap = (int)Math.Round(10 * scale);

        var mainPos = _mainAppWindow.Position;
        var mainSize = _mainAppWindow.Size;

        var display = DisplayArea.GetFromWindowId(_mainAppWindow.Id, DisplayAreaFallback.Primary);
        var work = display.WorkArea;

        int x = mainPos.X + (mainSize.Width - pw) / 2;
        int y;

        // Decide inteligentemente se abre abaixo, acima, à direita ou à esquerda da barra
        bool isVertical = mainSize.Height > mainSize.Width * 1.5;
        if (isVertical)
        {
            y = mainPos.Y + (mainSize.Height - ph) / 2;
            bool onLeftHalf = (mainPos.X + mainSize.Width / 2) < (work.X + work.Width / 2);
            x = onLeftHalf ? mainPos.X + mainSize.Width + gap : mainPos.X - pw - gap;
        }
        else
        {
            bool onTopHalf = (mainPos.Y + mainSize.Height / 2) < (work.Y + work.Height / 2);
            y = onTopHalf ? mainPos.Y + mainSize.Height + gap : mainPos.Y - ph - gap;
        }

        // Clampa dentro da WorkArea do monitor atual
        x = Math.Clamp(x, work.X + 8, Math.Max(work.X + 8, work.X + work.Width - pw - 8));
        y = Math.Clamp(y, work.Y + 8, Math.Max(work.Y + 8, work.Y + work.Height - ph - 8));

        popupAppWindow.MoveAndResize(new RectInt32(x, y, pw, ph));
    }

    #region Arraste Manual Multi-Monitor

    public void BeginManualDrag(Window window, Action<double, double>? onMoved, Action<double, double>? onCompleted)
    {
        if (_mainAppWindow == null) return;
        NativeMethods.GetCursorPos(out _dragStartCursor);
        _dragStartWindowPos = _mainAppWindow.Position;
        _isDragging = true;
    }

    public void ContinueManualDrag(Window window, Action<double, double>? onMoved)
    {
        if (!_isDragging || _mainAppWindow == null) return;
        if (!NativeMethods.GetCursorPos(out var current)) return;

        int newX = _dragStartWindowPos.X + (current.X - _dragStartCursor.X);
        int newY = _dragStartWindowPos.Y + (current.Y - _dragStartCursor.Y);

        _mainAppWindow.Move(new PointInt32(newX, newY));
        _lastVisibleRect = new RectInt32(newX, newY, _mainAppWindow.Size.Width, _mainAppWindow.Size.Height);
        onMoved?.Invoke(newX, newY);
    }

    public void EndManualDrag(Action<double, double>? onCompleted)
    {
        if (!_isDragging || _mainAppWindow == null) return;
        _isDragging = false;
        var pos = _mainAppWindow.Position;
        onCompleted?.Invoke(pos.X, pos.Y);
    }

    #endregion

    #region Windows AppBar (SHAppBarMessage)

    public void RegisterOrUpdateAppBar(AppSettings settings)
    {
        if (_mainHwnd == IntPtr.Zero || _mainAppWindow == null) return;

        var monitor = GetTargetMonitor(settings.MonitorIndex);
        double scale = CurrentDpiScale;
        int thicknessPx = (int)Math.Round(Math.Clamp(settings.BarThickness, 48, 86) * scale);

        var abd = new NativeMethods.APPBARDATA
        {
            cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>(),
            hWnd = _mainHwnd
        };

        if (!_appBarRegistered)
        {
            _appBarCallbackMsg = NativeMethods.RegisterWindowMessage("AuraBar_WinUI_AppBarCallback");
            abd.uCallbackMessage = _appBarCallbackMsg;
            NativeMethods.SHAppBarMessage(NativeMethods.ABM_NEW, ref abd);
            _appBarRegistered = true;
        }

        abd.uEdge = settings.Position switch
        {
            DockEdge.Bottom => NativeMethods.ABE_BOTTOM,
            DockEdge.Left => NativeMethods.ABE_LEFT,
            DockEdge.Right => NativeMethods.ABE_RIGHT,
            _ => NativeMethods.ABE_TOP
        };

        abd.rc = settings.Position switch
        {
            DockEdge.Bottom => new NativeMethods.RECT
            {
                Left = monitor.X,
                Right = monitor.X + monitor.Width,
                Top = monitor.Y + monitor.Height - thicknessPx,
                Bottom = monitor.Y + monitor.Height
            },
            DockEdge.Left => new NativeMethods.RECT
            {
                Left = monitor.X,
                Right = monitor.X + thicknessPx + (int)(16 * scale),
                Top = monitor.Y,
                Bottom = monitor.Y + monitor.Height
            },
            DockEdge.Right => new NativeMethods.RECT
            {
                Left = monitor.X + monitor.Width - thicknessPx - (int)(16 * scale),
                Right = monitor.X + monitor.Width,
                Top = monitor.Y,
                Bottom = monitor.Y + monitor.Height
            },
            _ => new NativeMethods.RECT
            {
                Left = monitor.X,
                Right = monitor.X + monitor.Width,
                Top = monitor.Y,
                Bottom = monitor.Y + thicknessPx
            }
        };

        NativeMethods.SHAppBarMessage(NativeMethods.ABM_QUERYPOS, ref abd);
        NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETPOS, ref abd);
    }

    public void UnregisterAppBar()
    {
        if (!_appBarRegistered || _mainHwnd == IntPtr.Zero) return;
        try
        {
            var abd = new NativeMethods.APPBARDATA
            {
                cbSize = Marshal.SizeOf<NativeMethods.APPBARDATA>(),
                hWnd = _mainHwnd
            };
            NativeMethods.SHAppBarMessage(NativeMethods.ABM_REMOVE, ref abd);
        }
        catch { }
        finally
        {
            _appBarRegistered = false;
        }
    }

    #endregion

    #region Multi-Monitor Discovery

    public IReadOnlyList<MonitorDescriptor> GetMonitors()
    {
        if (_cachedMonitors != null && (DateTime.UtcNow - _monitorsCacheUtc).TotalSeconds < 4.0)
            return _cachedMonitors;

        var list = new List<MonitorDescriptor>();
        try
        {
            var areas = DisplayArea.FindAll();
            for (int i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                list.Add(new MonitorDescriptor(
                    Index: i,
                    DisplayName: $"Monitor {i + 1}",
                    X: a.OuterBounds.X,
                    Y: a.OuterBounds.Y,
                    Width: a.OuterBounds.Width,
                    Height: a.OuterBounds.Height,
                    WorkX: a.WorkArea.X,
                    WorkY: a.WorkArea.Y,
                    WorkWidth: a.WorkArea.Width,
                    WorkHeight: a.WorkArea.Height,
                    IsPrimary: a.IsPrimary));
            }
        }
        catch { }

        if (list.Count == 0)
        {
            list.Add(new MonitorDescriptor(0, "Monitor 1", 0, 0, 1920, 1080, 0, 0, 1920, 1040, true));
        }

        _cachedMonitors = list;
        _monitorsCacheUtc = DateTime.UtcNow;
        return list;
    }

    private MonitorDescriptor GetTargetMonitor(int monitorIndex)
    {
        var monitors = GetMonitors();
        if (monitorIndex >= 0 && monitorIndex < monitors.Count)
            return monitors[monitorIndex];
        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    private static double GetDpiScaleForWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return 1.0;
        uint dpi = NativeMethods.GetDpiForWindow(hwnd);
        return dpi > 0 ? dpi / 96.0 : 1.0;
    }

    public void Shutdown() => UnregisterAppBar();

    #endregion
}


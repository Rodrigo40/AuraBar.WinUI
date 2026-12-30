using AuraBar.WinUI.Interop;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using WinRT.Interop;

namespace AuraBar.WinUI.Views;

public enum ScreenSelectionAction
{
    Read,
    Search,
    Guess,
    Copy,
    ReadFullScreen
}

public sealed record ScreenSelectionOutcome(
    ScreenSelectionAction Action,
    int PhysicalX,
    int PhysicalY,
    int PhysicalWidth,
    int PhysicalHeight);

/// <summary>
/// Sobreposição fullscreen para selecionar qualquer área do ecrã com o mouse e executar:
/// Ler com Voz Natural, Pesquisar, Adivinhar com IA ou Copiar Texto (OCR).
/// </summary>
public sealed partial class ScreenSelectionOverlayWindow : Window
{
    private readonly IntPtr _hwnd;
    private readonly int _virtX;
    private readonly int _virtY;
    private readonly int _virtW;
    private readonly int _virtH;
    private readonly double _dpiScale;
    private readonly ScreenSelectionAction? _presetAction;

    private bool _dragging;
    private Point _startDip;
    private Rect _selectedDip;

    public event Action<ScreenSelectionOutcome>? SelectionCompleted;

    public ScreenSelectionOverlayWindow(ScreenSelectionAction? presetAction = null)
    {
        _presetAction = presetAction;
        InitializeComponent();

        _hwnd = WindowNative.GetWindowHandle(this);
        _virtX = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        _virtY = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        _virtW = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        _virtH = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

        uint dpi = NativeMethods.GetDpiForWindow(_hwnd);
        _dpiScale = dpi > 0 ? dpi / 96.0 : 1.0;

        // Janela sem borda, sempre no topo, translúcida cobrindo todo o ecrã virtual
        nint style = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE);
        style &= ~(NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME | NativeMethods.WS_MINIMIZEBOX | NativeMethods.WS_MAXIMIZEBOX | NativeMethods.WS_SYSMENU | NativeMethods.WS_BORDER | NativeMethods.WS_DLGFRAME);
        style |= NativeMethods.WS_POPUP;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE, style);

        nint ex = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex |= NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, ex);

        NativeMethods.SetLayeredWindowAttributes(_hwnd, 0, 175, NativeMethods.LWA_ALPHA);
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, _virtX, _virtY, _virtW, _virtH, NativeMethods.SWP_FRAMECHANGED);

        InstructionText.Text = presetAction switch
        {
            ScreenSelectionAction.Read => "🔊 Selecionar para LER • Arraste sobre o texto que deseja ouvir com voz natural (ESC cancela)",
            ScreenSelectionAction.Search => "🔍 Selecionar para PESQUISAR • Arraste sobre o texto para pesquisar (ESC cancela)",
            ScreenSelectionAction.Guess => "✨ Selecionar para ADIVINHAR (IA) • Arraste sobre qualquer área/imagem/texto (ESC cancela)",
            _ => "✂️ Arraste na tela para selecionar • Ler, Pesquisar ou Adivinhar com IA • ESC para cancelar"
        };

        Activated += (_, _) => OverlayRoot.Focus(FocusState.Programmatic);
    }

    private void OverlayRoot_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
            Close();
    }

    private void OverlayRoot_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(OverlayRoot).Properties.IsLeftButtonPressed) return;

        // Se clicou dentro da barra de ações, deixa o botão tratar
        if (ActionBar.Visibility == Visibility.Visible)
        {
            var ptCheck = e.GetCurrentPoint(ActionBar).Position;
            if (ptCheck.X >= 0 && ptCheck.Y >= 0 && ptCheck.X <= ActionBar.ActualWidth && ptCheck.Y <= ActionBar.ActualHeight)
                return;
        }

        _dragging = true;
        _startDip = e.GetCurrentPoint(OverlayRoot).Position;
        ActionBar.Visibility = Visibility.Collapsed;
        SelectionRect.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        OverlayRoot.CapturePointer(e.Pointer);
        UpdateVisualSelection(_startDip, _startDip);
    }

    private void OverlayRoot_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        var cur = e.GetCurrentPoint(OverlayRoot).Position;
        UpdateVisualSelection(_startDip, cur);
    }

    private void OverlayRoot_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        OverlayRoot.ReleasePointerCapture(e.Pointer);

        var end = e.GetCurrentPoint(OverlayRoot).Position;
        UpdateVisualSelection(_startDip, end);

        if (_selectedDip.Width < 12 || _selectedDip.Height < 12)
        {
            SelectionRect.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            return;
        }

        if (_presetAction.HasValue)
        {
            DispatchAction(_presetAction.Value);
            return;
        }

        // Posiciona a barra de ações logo abaixo da seleção
        double barLeft = Math.Clamp(_selectedDip.X, 16, Math.Max(16, OverlayRoot.ActualWidth - 540));
        double barTop = _selectedDip.Y + _selectedDip.Height + 10;
        if (barTop + 56 > OverlayRoot.ActualHeight)
            barTop = Math.Max(68, _selectedDip.Y - 56);

        ActionBar.Margin = new Thickness(barLeft, barTop, 0, 0);
        ActionBar.Visibility = Visibility.Visible;
    }

    private void UpdateVisualSelection(Point a, Point b)
    {
        double x = Math.Min(a.X, b.X);
        double y = Math.Min(a.Y, b.Y);
        double w = Math.Abs(b.X - a.X);
        double h = Math.Abs(b.Y - a.Y);
        _selectedDip = new Rect(x, y, w, h);

        Canvas.SetLeft(SelectionRect, x);
        Canvas.SetTop(SelectionRect, y);
        SelectionRect.Width = Math.Max(2, w);
        SelectionRect.Height = Math.Max(2, h);

        SizeBadgeText.Text = $"{(int)Math.Round(w * _dpiScale)} × {(int)Math.Round(h * _dpiScale)} px";
        Canvas.SetLeft(SizeBadge, x);
        Canvas.SetTop(SizeBadge, Math.Max(8, y - 28));
    }

    private void DispatchAction(ScreenSelectionAction action)
    {
        int px = _virtX + (int)Math.Round(_selectedDip.X * _dpiScale);
        int py = _virtY + (int)Math.Round(_selectedDip.Y * _dpiScale);
        int pw = Math.Max(10, (int)Math.Round(_selectedDip.Width * _dpiScale));
        int ph = Math.Max(10, (int)Math.Round(_selectedDip.Height * _dpiScale));

        // Oculta a janela imediatamente antes do callback capturar os pixels limpos
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
        var outcome = new ScreenSelectionOutcome(action, px, py, pw, ph);
        Close();
        SelectionCompleted?.Invoke(outcome);
    }

    private void ActionReadBtn_Click(object sender, RoutedEventArgs e) => DispatchAction(ScreenSelectionAction.Read);
    private void ActionSearchBtn_Click(object sender, RoutedEventArgs e) => DispatchAction(ScreenSelectionAction.Search);
    private void ActionGuessBtn_Click(object sender, RoutedEventArgs e) => DispatchAction(ScreenSelectionAction.Guess);
    private void ActionCopyBtn_Click(object sender, RoutedEventArgs e) => DispatchAction(ScreenSelectionAction.Copy);

    private void ReadFullScreenBtn_Click(object sender, RoutedEventArgs e)
    {
        NativeMethods.ShowWindow(_hwnd, NativeMethods.SW_HIDE);
        Close();
        SelectionCompleted?.Invoke(new ScreenSelectionOutcome(ScreenSelectionAction.ReadFullScreen, _virtX, _virtY, _virtW, _virtH));
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e) => Close();
}


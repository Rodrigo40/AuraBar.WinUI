using System.Runtime.InteropServices;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using Windows.System;

namespace AuraBar.WinUI.Services;

public enum GlobalHotkeyAction
{
    Search = 101,
    Ai = 102,
    AppDrawer = 103,
    ControlCenter = 104,
    ToggleMinimize = 105,
    Settings = 106,
    MediaPlayPause = 107,
    ToggleDarkMode = 108,
    ToggleMic = 109,
    Screenshot = 110,
    Clipboard = 111,
    Timer = 112,
    ScreenSelect = 113,
    ReadFullScreen = 114,
    VoiceCommand = 115
}

/// <summary>
/// Gerencia teclas de atalho globais do Windows via RegisterHotKey + subclassing de WM_HOTKEY.
/// Funciona mesmo quando a RRZC BAR não está em foco ou está minimizada no Robô Vivo.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private IntPtr _hwnd;
    private IntPtr _prevWndProc;
    private NativeMethods.WndProcDelegate? _wndProcDelegate;
    private readonly HashSet<int> _registeredIds = [];
    private bool _disposed;

    public event Action<GlobalHotkeyAction>? HotkeyPressed;
    public int RegisteredCount => _registeredIds.Count;
    public List<string> FailedBindings { get; } = [];

    public void Attach(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || _hwnd == hwnd) return;
        _hwnd = hwnd;

        _wndProcDelegate = WndProc;
        IntPtr newProcPtr = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
        _prevWndProc = NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, newProcPtr);
    }

    public void ApplySettings(AppSettings cfg)
    {
        UnregisterAll();
        FailedBindings.Clear();

        if (_hwnd == IntPtr.Zero || !cfg.EnableGlobalHotkeys) return;

        TryRegister(GlobalHotkeyAction.Search, cfg.HotkeySearchEnabled, cfg.HotkeySearch);
        TryRegister(GlobalHotkeyAction.Ai, cfg.HotkeyAiEnabled, cfg.HotkeyAi);
        TryRegister(GlobalHotkeyAction.AppDrawer, cfg.HotkeyAppDrawerEnabled, cfg.HotkeyAppDrawer);
        TryRegister(GlobalHotkeyAction.ControlCenter, cfg.HotkeyControlCenterEnabled, cfg.HotkeyControlCenter);
        TryRegister(GlobalHotkeyAction.ToggleMinimize, cfg.HotkeyToggleMinimizeEnabled, cfg.HotkeyToggleMinimize);
        TryRegister(GlobalHotkeyAction.Settings, cfg.HotkeySettingsEnabled, cfg.HotkeySettings);
        TryRegister(GlobalHotkeyAction.MediaPlayPause, cfg.HotkeyMediaPlayPauseEnabled, cfg.HotkeyMediaPlayPause);
        TryRegister(GlobalHotkeyAction.ToggleDarkMode, cfg.HotkeyToggleDarkModeEnabled, cfg.HotkeyToggleDarkMode);
        TryRegister(GlobalHotkeyAction.ToggleMic, cfg.HotkeyToggleMicEnabled, cfg.HotkeyToggleMic);
        TryRegister(GlobalHotkeyAction.Screenshot, cfg.HotkeyScreenshotEnabled, cfg.HotkeyScreenshot);
        TryRegister(GlobalHotkeyAction.Clipboard, cfg.HotkeyClipboardEnabled, cfg.HotkeyClipboard);
        TryRegister(GlobalHotkeyAction.Timer, cfg.HotkeyTimerEnabled, cfg.HotkeyTimer);
        TryRegister(GlobalHotkeyAction.ScreenSelect, cfg.HotkeyScreenSelectEnabled, cfg.HotkeyScreenSelect);
        TryRegister(GlobalHotkeyAction.ReadFullScreen, cfg.HotkeyReadScreenEnabled, cfg.HotkeyReadScreen);
        TryRegister(GlobalHotkeyAction.VoiceCommand, cfg.HotkeyVoiceCommandEnabled, cfg.HotkeyVoiceCommand);
    }

    private void TryRegister(GlobalHotkeyAction action, bool enabled, string? shortcutText)
    {
        if (!enabled || string.IsNullOrWhiteSpace(shortcutText)) return;
        if (!TryParseShortcut(shortcutText, out uint mods, out uint vk)) return;

        int id = (int)action;
        if (NativeMethods.RegisterHotKey(_hwnd, id, mods | NativeMethods.MOD_NOREPEAT, vk))
        {
            _registeredIds.Add(id);
        }
        else
        {
            FailedBindings.Add($"{action}: {shortcutText}");
        }
    }

    public void UnregisterAll()
    {
        if (_hwnd == IntPtr.Zero) return;
        foreach (int id in _registeredIds)
        {
            try { NativeMethods.UnregisterHotKey(_hwnd, id); } catch { }
        }
        _registeredIds.Clear();
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (Enum.IsDefined(typeof(GlobalHotkeyAction), id))
                HotkeyPressed?.Invoke((GlobalHotkeyAction)id);
            return IntPtr.Zero;
        }

        return _prevWndProc != IntPtr.Zero
            ? NativeMethods.CallWindowProc(_prevWndProc, hWnd, msg, wParam, lParam)
            : IntPtr.Zero;
    }

    public static bool TryParseShortcut(string text, out uint modifiers, out uint virtualKey)
    {
        modifiers = 0;
        virtualKey = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        foreach (var raw in parts)
        {
            string token = raw.ToUpperInvariant();
            switch (token)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= NativeMethods.MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= NativeMethods.MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= NativeMethods.MOD_SHIFT;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= NativeMethods.MOD_WIN;
                    break;
                default:
                    virtualKey = ParseVirtualKey(token);
                    break;
            }
        }

        return virtualKey != 0 && modifiers != 0;
    }

    public static string FormatKeyCombo(bool ctrl, bool alt, bool shift, bool win, VirtualKey key)
    {
        if (key is VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl
            or VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu
            or VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift
            or VirtualKey.LeftWindows or VirtualKey.RightWindows
            or VirtualKey.None)
        {
            return string.Empty;
        }

        if (!ctrl && !alt && !shift && !win)
            return string.Empty;

        var list = new List<string>(4);
        if (ctrl) list.Add("Ctrl");
        if (alt) list.Add("Alt");
        if (shift) list.Add("Shift");
        if (win) list.Add("Win");

        string keyName = key switch
        {
            VirtualKey.Space => "Space",
            VirtualKey.Escape => "Esc",
            VirtualKey.Enter => "Enter",
            VirtualKey.Tab => "Tab",
            VirtualKey.Back => "Backspace",
            >= VirtualKey.Number0 and <= VirtualKey.Number9 => ((int)key - (int)VirtualKey.Number0).ToString(),
            _ => key.ToString()
        };

        list.Add(keyName);
        return string.Join("+", list);
    }

    private static uint ParseVirtualKey(string token)
    {
        if (token.Length == 1)
        {
            char c = token[0];
            if (c is >= 'A' and <= 'Z') return c;
            if (c is >= '0' and <= '9') return c;
        }

        return token switch
        {
            "SPACE" or "ESPAÇO" or "ESPACO" => 0x20,
            "ENTER" or "RETURN" => 0x0D,
            "TAB" => 0x09,
            "ESC" or "ESCAPE" => 0x1B,
            "BACKSPACE" or "BACK" => 0x08,
            "DELETE" or "DEL" => 0x2E,
            "INSERT" or "INS" => 0x2D,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            "UP" => 0x26,
            "DOWN" => 0x28,
            "LEFT" => 0x25,
            "RIGHT" => 0x27,
            "F1" => 0x70, "F2" => 0x71, "F3" => 0x72, "F4" => 0x73,
            "F5" => 0x74, "F6" => 0x75, "F7" => 0x76, "F8" => 0x77,
            "F9" => 0x78, "F10" => 0x79, "F11" => 0x7A, "F12" => 0x7B,
            _ => Enum.TryParse<VirtualKey>(token, true, out var vk) ? (uint)vk : 0
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        if (_hwnd != IntPtr.Zero && _prevWndProc != IntPtr.Zero)
        {
            try { NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, _prevWndProc); } catch { }
            _prevWndProc = IntPtr.Zero;
        }
    }
}


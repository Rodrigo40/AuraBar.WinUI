using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Interop;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Extrai ícones nativos do Windows (.exe, .lnk, .ico) via SHGetFileInfo + GDI32 GetDIBits
/// diretamente para WriteableBitmap do WinUI 3 (sem dependência de System.Drawing/GDI+).
/// </summary>
public sealed class IconService : IIconService
{
    private readonly ConcurrentDictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? GetIcon(string targetPath, bool useRealIcon)
    {
        if (!useRealIcon || string.IsNullOrWhiteSpace(targetPath))
            return null;

        if (targetPath.StartsWith("ms-", StringComparison.OrdinalIgnoreCase) ||
            targetPath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null;

        return _cache.GetOrAdd(targetPath, ResolveIcon);
    }

    public void ClearCache() => _cache.Clear();

    private static ImageSource? ResolveIcon(string path)
    {
        try
        {
            if (path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr hbm = ShellAppsInterop.TryGetShellIconBitmap(path, 48);
                if (hbm != IntPtr.Zero)
                {
                    try { return ConvertHBitmapToWriteableBitmap(hbm); }
                    finally { NativeMethods.DeleteObject(hbm); }
                }
                return null;
            }

            string resolved = ResolveExecutablePath(path);
            var shfi = new NativeMethods.SHFILEINFO();
            uint flags = NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON;

            if (!File.Exists(resolved) && !Directory.Exists(resolved))
                flags |= NativeMethods.SHGFI_USEFILEATTRIBUTES;

            IntPtr result = NativeMethods.SHGetFileInfo(
                resolved,
                NativeMethods.FILE_ATTRIBUTE_NORMAL,
                ref shfi,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                flags);

            if (result == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
                return null;

            try
            {
                return ConvertHIconToWriteableBitmap(shfi.hIcon);
            }
            finally
            {
                NativeMethods.DestroyIcon(shfi.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static WriteableBitmap? ConvertHIconToWriteableBitmap(IntPtr hIcon)
    {
        if (!NativeMethods.GetIconInfo(hIcon, out var iconInfo))
            return null;

        try
        {
            if (iconInfo.hbmColor == IntPtr.Zero) return null;
            return ConvertHBitmapToWriteableBitmap(iconInfo.hbmColor);
        }
        finally
        {
            if (iconInfo.hbmColor != IntPtr.Zero) NativeMethods.DeleteObject(iconInfo.hbmColor);
            if (iconInfo.hbmMask != IntPtr.Zero) NativeMethods.DeleteObject(iconInfo.hbmMask);
        }
    }

    private static WriteableBitmap? ConvertHBitmapToWriteableBitmap(IntPtr hBitmap)
    {
        if (NativeMethods.GetObject(hBitmap, Marshal.SizeOf<NativeMethods.BITMAP>(), out var bmp) == 0)
            return null;

        int width = bmp.bmWidth;
        int height = bmp.bmHeight;
        if (width <= 0 || height <= 0) return null;

        var bmi = new NativeMethods.BITMAPINFOHEADER
        {
            biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
            biWidth = width,
            biHeight = -height, // Top-down DIB
            biPlanes = 1,
            biBitCount = 32,
            biCompression = NativeMethods.BI_RGB
        };

        byte[] pixels = new byte[width * height * 4];
        IntPtr hdc = NativeMethods.GetDC(IntPtr.Zero);
        try
        {
            int lines = NativeMethods.GetDIBits(
                hdc, hBitmap, 0, (uint)height, pixels, ref bmi, NativeMethods.DIB_RGB_COLORS);
            if (lines == 0) return null;
        }
        finally
        {
            NativeMethods.ReleaseDC(IntPtr.Zero, hdc);
        }

        // Verifica se todos os alphas são 0 (ícones antigos sem canal alpha pré-multiplicado)
        bool hasAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0) { hasAlpha = true; break; }
        }

        if (!hasAlpha)
        {
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = 255;
        }
        else
        {
            // Pré-multiplica alpha para renderização nítida no WinUI 3 WriteableBitmap
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte a = pixels[i + 3];
                if (a < 255)
                {
                    pixels[i] = (byte)(pixels[i] * a / 255);
                    pixels[i + 1] = (byte)(pixels[i + 1] * a / 255);
                    pixels[i + 2] = (byte)(pixels[i + 2] * a / 255);
                }
            }
        }

        var wb = new WriteableBitmap(width, height);
        using var stream = wb.PixelBuffer.AsStream();
        stream.Write(pixels, 0, pixels.Length);
        wb.Invalidate();
        return wb;
    }

    private static string ResolveExecutablePath(string input)
    {
        if (File.Exists(input) || Directory.Exists(input))
            return input;

        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), input),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), input),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), input),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", input)
        };

        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string c = Path.Combine(dir.Trim(), input);
                    if (File.Exists(c)) return c;
                }
                catch { }
            }
        }

        return input;
    }
}


using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using AuraBar.WinUI.Interop;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AuraBar.WinUI.Services;

public sealed record ScreenCaptureResult(
    int Width,
    int Height,
    byte[] BgraPixels,
    byte[] PngBytes,
    string ExtractedText);

/// <summary>
/// Captura o ecrã inteiro ou uma região selecionada via GDI32 BitBlt + executa OCR nativo do Windows (Windows.Media.Ocr)
/// e gera PNG em memória para análise visual ("Adivinhar" com IA).
/// </summary>
public sealed class ScreenReaderOcrService
{
    public async Task<ScreenCaptureResult?> CaptureAndReadFullScreenAsync()
    {
        int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        int w = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        int h = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0) return null;
        return await CaptureAndReadRegionAsync(x, y, w, h);
    }

    public async Task<ScreenCaptureResult?> CaptureAndReadRegionAsync(int x, int y, int width, int height)
    {
        if (width < 8 || height < 8) return null;

        byte[]? bgra = CaptureRegionBgra(x, y, width, height);
        if (bgra == null || bgra.Length == 0) return null;

        using var sb = SoftwareBitmap.CreateCopyFromBuffer(
            bgra.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            width,
            height,
            BitmapAlphaMode.Premultiplied);

        string text = await RunOcrAsync(sb);
        byte[] png = await EncodePngAsync(sb);
        return new ScreenCaptureResult(width, height, bgra, png, text);
    }

    private static byte[]? CaptureRegionBgra(int x, int y, int width, int height)
    {
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;

        try
        {
            screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return null;

            memDc = NativeMethods.CreateCompatibleDC(screenDc);
            hBitmap = NativeMethods.CreateCompatibleBitmap(screenDc, width, height);
            oldObj = NativeMethods.SelectObject(memDc, hBitmap);

            if (!NativeMethods.BitBlt(memDc, 0, 0, width, height, screenDc, x, y, NativeMethods.SRCCOPY))
                return null;

            var bmi = new NativeMethods.BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<NativeMethods.BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height, // top-down BGRA
                biPlanes = 1,
                biBitCount = 32,
                biCompression = NativeMethods.BI_RGB
            };

            byte[] pixels = new byte[width * height * 4];
            int lines = NativeMethods.GetDIBits(memDc, hBitmap, 0, (uint)height, pixels, ref bmi, NativeMethods.DIB_RGB_COLORS);
            if (lines == 0) return null;

            // Garante canal alfa opaco (BitBlt de tela costuma retornar alpha=0)
            for (int i = 3; i < pixels.Length; i += 4)
                pixels[i] = 255;

            return pixels;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) NativeMethods.SelectObject(memDc, oldObj);
            if (hBitmap != IntPtr.Zero) NativeMethods.DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero) NativeMethods.DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static async Task<string> RunOcrAsync(SoftwareBitmap bitmap)
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                ?? OcrEngine.TryCreateFromLanguage(new Language("pt-BR"))
                ?? OcrEngine.TryCreateFromLanguage(new Language("pt-PT"))
                ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"));

            if (engine == null)
                return string.Empty;

            var result = await engine.RecognizeAsync(bitmap);
            if (result == null) return string.Empty;

            var lines = result.Lines
                .Select(l => l.Text?.Trim())
                .Where(t => !string.IsNullOrWhiteSpace(t));

            return string.Join(Environment.NewLine, lines);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static async Task<byte[]> EncodePngAsync(SoftwareBitmap bitmap)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetSoftwareBitmap(bitmap);
            // Redimensiona apenas se for muito grande (>1400px) para envio rápido à IA
            if (bitmap.PixelWidth > 1400)
            {
                double ratio = 1400.0 / bitmap.PixelWidth;
                encoder.BitmapTransform.ScaledWidth = 1400;
                encoder.BitmapTransform.ScaledHeight = (uint)Math.Max(1, Math.Round(bitmap.PixelHeight * ratio));
            }
            await encoder.FlushAsync();
            byte[] bytes = new byte[stream.Size];
            stream.Seek(0);
            await stream.ReadAsync(bytes.AsBuffer(), (uint)bytes.Length, InputStreamOptions.None);
            return bytes;
        }
        catch
        {
            return [];
        }
    }
}


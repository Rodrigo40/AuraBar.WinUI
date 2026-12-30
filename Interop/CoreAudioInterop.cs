using System.Runtime.InteropServices;

namespace AuraBar.WinUI.Interop;

/// <summary>
/// Interop COM com Windows CoreAudio:
/// - IAudioEndpointVolume: controla mudo e volume real do Microfone e Saída Principal
/// - IAudioMeterInformation: lê o nível de pico de áudio em tempo real para o modo Neon Audio-Reactive
/// </summary>
public static class CoreAudioInterop
{
    private const int CLSCTX_ALL = 23;

    private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr pNotify);
        int UnregisterControlChangeNotify(IntPtr pNotify);
        int GetChannelCount(out int pnChannelCount);
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
        int GetMasterVolumeLevel(out float pfLevelDB);
        int GetMasterVolumeLevelScalar(out float pfLevel);
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    [ComImport]
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float pfPeak);
        int GetMeteringChannelCount(out int pnChannelCount);
        int GetChannelsPeakValues(int u32ChannelCount, [Out] float[] afPeakValues);
        int QueryHardwareSupport(out int pdwHardwareSupportMask);
    }

    private static T? ActivateDefault<T>(EDataFlow flow) where T : class
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? device = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            int hr = enumerator.GetDefaultAudioEndpoint(flow, ERole.eConsole, out device);
            if (hr != 0 || device == null) return null;

            Guid iid = typeof(T).GUID;
            hr = device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj);
            if (hr != 0 || obj == null) return null;
            return (T)obj;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (device != null) Marshal.ReleaseComObject(device);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    public static (bool muted, double volumePercent) GetMasterState() => GetState(EDataFlow.eRender);
    public static (bool muted, double volumePercent) GetMicState() => GetState(EDataFlow.eCapture);

    public static bool SetMasterMute(bool mute) => SetMute(EDataFlow.eRender, mute);
    public static bool SetMicMute(bool mute) => SetMute(EDataFlow.eCapture, mute);

    public static bool SetMasterVolume(double percent) => SetVolume(EDataFlow.eRender, percent);
    public static bool SetMicVolume(double percent) => SetVolume(EDataFlow.eCapture, percent);

    /// <summary>
    /// Retorna o nível de pico do áudio do sistema (0.0 a 1.0) para reatividade das bordas Neon.
    /// </summary>
    public static float GetRenderAudioPeak()
    {
        var meter = ActivateDefault<IAudioMeterInformation>(EDataFlow.eRender);
        if (meter == null) return 0f;
        try
        {
            return meter.GetPeakValue(out float peak) == 0 ? Math.Clamp(peak, 0f, 1f) : 0f;
        }
        catch
        {
            return 0f;
        }
        finally
        {
            Marshal.ReleaseComObject(meter);
        }
    }

    private static (bool muted, double volumePercent) GetState(EDataFlow flow)
    {
        var ep = ActivateDefault<IAudioEndpointVolume>(flow);
        if (ep == null) return (false, 0);
        try
        {
            ep.GetMute(out bool muted);
            ep.GetMasterVolumeLevelScalar(out float level);
            return (muted, Math.Clamp(Math.Round(level * 100.0), 0, 100));
        }
        catch
        {
            return (false, 0);
        }
        finally
        {
            Marshal.ReleaseComObject(ep);
        }
    }

    private static bool SetMute(EDataFlow flow, bool mute)
    {
        var ep = ActivateDefault<IAudioEndpointVolume>(flow);
        if (ep == null) return false;
        try
        {
            Guid ctx = Guid.Empty;
            return ep.SetMute(mute, ref ctx) == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.ReleaseComObject(ep);
        }
    }

    private static bool SetVolume(EDataFlow flow, double percent)
    {
        var ep = ActivateDefault<IAudioEndpointVolume>(flow);
        if (ep == null) return false;
        try
        {
            Guid ctx = Guid.Empty;
            float scalar = (float)Math.Clamp(percent / 100.0, 0.0, 1.0);
            return ep.SetMasterVolumeLevelScalar(scalar, ref ctx) == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.ReleaseComObject(ep);
        }
    }
}


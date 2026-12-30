using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using AuraBar.WinUI.Core.Constants;
using AuraBar.WinUI.Core.Interfaces;
using AuraBar.WinUI.Core.Models;
using AuraBar.WinUI.Interop;
using Microsoft.Win32;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace AuraBar.WinUI.Services;

/// <summary>
/// Integração real com APIs nativas do Windows 10/11:
/// - Windows.Devices.Radios (Wi-Fi e Bluetooth nativos via WinRT)
/// - NetworkOperatorTetheringManager (Hotspot Móvel nativo via WinRT)
/// - Registro do Windows + WM_SETTINGCHANGE (Modo Escuro / Privacidade Câmera & Localização)
/// - CoreAudio COM (Mute/Volume de Microfone e Saída + Peak Level para Neon Audio-Reactive)
/// - Telemetria em tempo real de CPU, RAM e Bateria
/// </summary>
public sealed class SystemControlService : ISystemControlService
{
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuSample;

    public SystemControlState ReadQuickState()
    {
        var state = new SystemControlState();

        var (micMuted, micVol) = CoreAudioInterop.GetMicState();
        state.MicMuted = micMuted;
        state.MicVolume = micVol;

        var (masterMuted, masterVol) = CoreAudioInterop.GetMasterState();
        state.MasterMuted = masterMuted;
        state.MasterVolume = masterVol;

        state.DarkModeEnabled = IsDarkModeEnabled();
        state.CameraAllowed = IsConsentAllowed(AppConstants.RegistryCameraConsentPath);
        state.LocationAllowed = IsConsentAllowed(AppConstants.RegistryLocationConsentPath);

        return state;
    }

    public async Task<SystemControlState> ReadFullStateAsync()
    {
        var state = ReadQuickState();

        try
        {
            var radios = await Radio.GetRadiosAsync();
            var wifiRadio = radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
            var btRadio = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);

            if (wifiRadio != null)
                state.WifiEnabled = wifiRadio.State == RadioState.On;

            if (btRadio != null)
                state.BluetoothEnabled = btRadio.State == RadioState.On;
        }
        catch { }

        try
        {
            var (wifiOn, ssid) = await Task.Run(ReadWifiSsidViaNetsh);
            if (!state.WifiEnabled && wifiOn) state.WifiEnabled = true;
            state.WifiSsid = ssid;
        }
        catch { }

        try
        {
            state.HotspotEnabled = GetHotspotOperationalState();
        }
        catch { }

        return state;
    }

    public float ReadAudioPeakLevel() => CoreAudioInterop.GetRenderAudioPeak();

    #region Microfone & Áudio

    public bool ToggleMicrophoneMute(out bool nowMuted)
    {
        var (current, _) = CoreAudioInterop.GetMicState();
        nowMuted = !current;
        return CoreAudioInterop.SetMicMute(nowMuted);
    }

    public bool SetMicrophoneVolume(double percent) => CoreAudioInterop.SetMicVolume(percent);

    public bool ToggleMasterMute(out bool nowMuted)
    {
        var (current, _) = CoreAudioInterop.GetMasterState();
        nowMuted = !current;
        return CoreAudioInterop.SetMasterMute(nowMuted);
    }

    public bool SetMasterVolume(double percent) => CoreAudioInterop.SetMasterVolume(percent);

    #endregion

    #region Modo Escuro

    public bool IsDarkModeEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppConstants.RegistryPersonalizePath, false);
            if (key?.GetValue("AppsUseLightTheme") is int v)
                return v == 0;
        }
        catch { }
        return true;
    }

    public bool ToggleDarkMode(out bool nowDark)
    {
        nowDark = !IsDarkModeEnabled();
        return SetDarkMode(nowDark);
    }

    public bool SetDarkMode(bool dark)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(AppConstants.RegistryPersonalizePath, true);
            int val = dark ? 0 : 1;
            key.SetValue("AppsUseLightTheme", val, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", val, RegistryValueKind.DWord);

            NativeMethods.SendMessageTimeout(
                NativeMethods.HWND_BROADCAST,
                NativeMethods.WM_SETTINGCHANGE,
                UIntPtr.Zero,
                "ImmersiveColorSet",
                NativeMethods.SMTO_ABORTIFHUNG,
                250,
                out _);
            return true;
        }
        catch
        {
            return false;
        }
    }

    #endregion

    #region Privacidade (Câmera & Localização)

    private static bool IsConsentAllowed(string subKey)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey, false);
            string? val = key?.GetValue("Value")?.ToString();
            return string.IsNullOrEmpty(val) || val.Equals("Allow", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }

    private static bool SetConsentAllowed(string subKey, bool allow)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(subKey, true);
            key.SetValue("Value", allow ? "Allow" : "Deny", RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool ToggleCameraAccess(out bool nowAllowed)
    {
        nowAllowed = !IsConsentAllowed(AppConstants.RegistryCameraConsentPath);
        return SetConsentAllowed(AppConstants.RegistryCameraConsentPath, nowAllowed);
    }

    public bool ToggleLocationAccess(out bool nowAllowed)
    {
        nowAllowed = !IsConsentAllowed(AppConstants.RegistryLocationConsentPath);
        return SetConsentAllowed(AppConstants.RegistryLocationConsentPath, nowAllowed);
    }

    #endregion

    #region Wi-Fi, Bluetooth e Hotspot (WinRT Nativo)

    public Task<(bool Success, bool NewState, string Message)> SetWifiStateAsync(bool enable)
        => SetRadioAsync(RadioKind.WiFi, "Wi-Fi", enable);

    public Task<(bool Success, bool NewState, string Message)> SetBluetoothStateAsync(bool enable)
        => SetRadioAsync(RadioKind.Bluetooth, "Bluetooth", enable);

    private static async Task<(bool Success, bool NewState, string Message)> SetRadioAsync(RadioKind kind, string label, bool enable)
    {
        try
        {
            var access = await Radio.RequestAccessAsync();
            if (access != RadioAccessStatus.Allowed)
                return (false, !enable, $"Permissão negada para alterar {label}. Abrindo Configurações.");

            var radios = await Radio.GetRadiosAsync();
            var radio = radios.FirstOrDefault(r => r.Kind == kind);
            if (radio == null)
                return (false, false, $"Adaptador {label} não encontrado.");

            var result = await radio.SetStateAsync(enable ? RadioState.On : RadioState.Off);
            if (result == RadioAccessStatus.Allowed)
            {
                bool actual = radio.State == RadioState.On;
                return (true, actual, $"{label} {(actual ? "ativado" : "desativado")}.");
            }

            return (false, radio.State == RadioState.On, $"Não foi possível alterar {label}.");
        }
        catch (Exception ex)
        {
            return (false, !enable, $"Erro ao controlar {label}: {ex.Message}");
        }
    }

    private static bool GetHotspotOperationalState()
    {
        var profile = NetworkInformation.GetInternetConnectionProfile();
        if (profile == null) return false;
        var mgr = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
        return mgr.TetheringOperationalState == TetheringOperationalState.On;
    }

    public async Task<(bool Success, bool NewState, string Message)> SetHotspotStateAsync(bool enable)
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile == null)
                return (false, false, "Sem conexão de internet ativa para compartilhar Hotspot.");

            var mgr = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
            var opResult = enable
                ? await mgr.StartTetheringAsync()
                : await mgr.StopTetheringAsync();

            if (opResult.Status == TetheringOperationStatus.Success)
            {
                bool active = mgr.TetheringOperationalState == TetheringOperationalState.On;
                return (true, active, $"Hotspot Móvel {(active ? "ativado" : "desativado")}.");
            }

            return (false, mgr.TetheringOperationalState == TetheringOperationalState.On,
                $"Hotspot retornou: {opResult.Status}.");
        }
        catch (Exception ex)
        {
            return (false, !enable, $"Erro no Hotspot: {ex.Message}");
        }
    }

    private static (bool enabled, string ssid) ReadWifiSsidViaNetsh()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = "wlan show interfaces",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return (false, "Wi-Fi");
            string text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(1200);

            bool connected = Regex.IsMatch(text, @"(State|Estado)\s*:\s*(connected|conectado)", RegexOptions.IgnoreCase);
            var match = Regex.Match(text, @"^\s*SSID\s*:\s*(.+)$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            string ssid = match.Success ? match.Groups[1].Value.Trim() : (connected ? "Conectado" : "Wi-Fi");
            bool radioOff = Regex.IsMatch(text, @"(Radio status|Status de rádio).*?(Off|Desligado)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return (!radioOff && connected, ssid);
        }
        catch
        {
            return (false, "Wi-Fi");
        }
    }

    #endregion

    #region Telemetria & Utilitários

    public SystemStatsSnapshot ReadSystemStats()
    {
        var snap = new SystemStatsSnapshot
        {
            CpuPercent = ReadCpuPercent(),
            MemoryPercent = ReadMemoryPercent()
        };

        if (NativeMethods.GetSystemPowerStatus(out var pwr) && pwr.BatteryLifePercent <= 100 && pwr.BatteryFlag != 128)
        {
            snap.BatteryPercent = pwr.BatteryLifePercent;
            snap.IsCharging = pwr.ACLineStatus == 1;
        }

        return snap;
    }

    private int ReadCpuPercent()
    {
        if (!NativeMethods.GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        ulong idle = ToUInt64(idleFt);
        ulong kernel = ToUInt64(kernelFt);
        ulong user = ToUInt64(userFt);

        if (!_hasCpuSample)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasCpuSample = true;
            return 0;
        }

        ulong idleDiff = idle - _prevIdle;
        ulong totalDiff = (kernel - _prevKernel) + (user - _prevUser);

        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        if (totalDiff == 0) return 0;
        double busy = (1.0 - (double)idleDiff / totalDiff) * 100.0;
        return (int)Math.Clamp(Math.Round(busy), 0, 100);
    }

    private static int ReadMemoryPercent()
    {
        var mem = new NativeMethods.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>() };
        return NativeMethods.GlobalMemoryStatusEx(ref mem) ? (int)mem.dwMemoryLoad : 0;
    }

    private static ulong ToUInt64(NativeMethods.FILETIME ft)
        => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    public void LockScreen()
    {
        try { NativeMethods.LockWorkStation(); } catch { }
    }

    public void OpenScreenClip() => LaunchTarget("ms-screenclip:");

    public void OpenWindowsSettings(string page = "")
        => LaunchTarget(string.IsNullOrWhiteSpace(page) ? "ms-settings:" : $"ms-settings:{page}");

    public bool LaunchTarget(string target, string arguments = "", string workingDir = "")
    {
        if (string.IsNullOrWhiteSpace(target)) return false;
        try
        {
            if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = target,
                    UseShellExecute = true
                });
                return true;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                Arguments = arguments,
                WorkingDirectory = workingDir,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool IsProcessRunning(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        try
        {
            return Process.GetProcessesByName(processName).Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public void SetStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(AppConstants.RegistryRunPath, true);
            if (enable)
            {
                string? exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                    key.SetValue("AuraBar.WinUI", $"\"{exe}\"", RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue("AuraBar.WinUI", false);
            }
        }
        catch { }
    }

    #endregion
}


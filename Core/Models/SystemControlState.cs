namespace AuraBar.WinUI.Core.Models;

public sealed class SystemControlState
{
    public bool MicMuted { get; set; }
    public double MicVolume { get; set; } = 100;
    public bool MasterMuted { get; set; }
    public double MasterVolume { get; set; } = 60;
    public bool CameraAllowed { get; set; } = true;
    public bool LocationAllowed { get; set; } = true;
    public bool DarkModeEnabled { get; set; } = true;
    public bool WifiEnabled { get; set; }
    public string WifiSsid { get; set; } = "Wi-Fi";
    public bool BluetoothEnabled { get; set; }
    public bool HotspotEnabled { get; set; }
}

public sealed class SystemStatsSnapshot
{
    public int CpuPercent { get; set; }
    public int MemoryPercent { get; set; }
    public int? BatteryPercent { get; set; }
    public bool IsCharging { get; set; }

    public string CompactSummary => BatteryPercent.HasValue
        ? $"CPU {CpuPercent}% • RAM {MemoryPercent}% • {(IsCharging ? "⚡" : "🔋")}{BatteryPercent}%"
        : $"CPU {CpuPercent}% • RAM {MemoryPercent}%";
}

public sealed record MonitorDescriptor(
    int Index,
    string DisplayName,
    int X,
    int Y,
    int Width,
    int Height,
    int WorkX,
    int WorkY,
    int WorkWidth,
    int WorkHeight,
    bool IsPrimary)
{
    public string Label => $"{DisplayName} ({Width}×{Height}){(IsPrimary ? " • Principal" : "")}";
}


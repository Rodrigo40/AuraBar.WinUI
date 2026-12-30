using System.Collections.Concurrent;
using Windows.Devices.Enumeration;

namespace AuraBar.WinUI.Services;

public sealed record UsbDeviceEventInfo(
    bool IsConnected,
    string DeviceName,
    string Subtitle,
    string? DriveRootPath,
    DateTime Timestamp);

/// <summary>
/// Monitor em tempo real de dispositivos USB conectados e desconectados no Windows
/// usando WinRT DeviceWatcher (GUID_DEVINTERFACE_USB_DEVICE) + detecção automática de unidades removíveis (Pen Drive / HD Externo).
/// Zero polling, 100% assíncrono e com anti-spam para dispositivos compostos.
/// </summary>
public sealed class UsbDeviceMonitorService : IDisposable
{
    private const string UsbDeviceAqsFilter =
        "System.Devices.InterfaceClassGuid:=\"{A5DCBF10-6530-11D2-901F-00C04FB951ED}\" AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";

    private readonly ConcurrentDictionary<string, string> _knownDevices = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _knownRemovableDrives = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _debounceLock = new();

    private DeviceWatcher? _watcher;
    private bool _initialEnumerationDone;
    private bool _disposed;
    private DateTime _lastEventUtc = DateTime.MinValue;
    private bool _lastEventConnected;
    private string _lastEventName = string.Empty;

    public event Action<UsbDeviceEventInfo>? UsbEventOccurred;

    public void Start()
    {
        if (_watcher != null || _disposed) return;

        SnapshotRemovableDrives();

        try
        {
            _watcher = DeviceInformation.CreateWatcher(UsbDeviceAqsFilter);
            _watcher.Added += OnDeviceAdded;
            _watcher.Removed += OnDeviceRemoved;
            _watcher.EnumerationCompleted += OnEnumerationCompleted;
            _watcher.Start();
        }
        catch { }
    }

    private void OnEnumerationCompleted(DeviceWatcher sender, object args)
    {
        _initialEnumerationDone = true;
    }

    private void OnDeviceAdded(DeviceWatcher sender, DeviceInformation info)
    {
        string name = string.IsNullOrWhiteSpace(info.Name) ? "Dispositivo USB" : info.Name.Trim();
        _knownDevices[info.Id] = name;

        if (!_initialEnumerationDone || _disposed) return;

        _ = Task.Run(async () =>
        {
            // Aguarda um instante para o Windows montar a letra de unidade caso seja Pen Drive / HD Externo
            await Task.Delay(550);
            var (driveRoot, driveDetails) = FindNewlyAddedDrive();

            if (!ShouldEmit(isConnected: true, name)) return;

            string titleName = !string.IsNullOrEmpty(driveRoot)
                ? (driveDetails ?? $"{name} ({driveRoot})")
                : name;
            string subtitle = !string.IsNullOrEmpty(driveRoot)
                ? $"Unidade removível pronta em {driveRoot}"
                : "Dispositivo USB conectado e pronto para uso";

            UsbEventOccurred?.Invoke(new UsbDeviceEventInfo(true, titleName, subtitle, driveRoot, DateTime.Now));
        });
    }

    private void OnDeviceRemoved(DeviceWatcher sender, DeviceInformationUpdate update)
    {
        string name = _knownDevices.TryRemove(update.Id, out var prev) && !string.IsNullOrWhiteSpace(prev)
            ? prev
            : "Dispositivo USB";

        if (!_initialEnumerationDone || _disposed) return;

        _ = Task.Run(async () =>
        {
            await Task.Delay(250);
            string? removedDrive = FindRemovedDrive();

            if (!ShouldEmit(isConnected: false, name)) return;

            string titleName = !string.IsNullOrEmpty(removedDrive)
                ? $"{name} ({removedDrive})"
                : name;
            string subtitle = !string.IsNullOrEmpty(removedDrive)
                ? $"Unidade removível {removedDrive} desconectada"
                : "Dispositivo USB removido do computador";

            UsbEventOccurred?.Invoke(new UsbDeviceEventInfo(false, titleName, subtitle, null, DateTime.Now));
        });
    }

    private bool ShouldEmit(bool isConnected, string name)
    {
        lock (_debounceLock)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastEventUtc).TotalMilliseconds < 700 &&
                _lastEventConnected == isConnected &&
                string.Equals(_lastEventName, name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            _lastEventUtc = now;
            _lastEventConnected = isConnected;
            _lastEventName = name;
            return true;
        }
    }

    private void SnapshotRemovableDrives()
    {
        lock (_knownRemovableDrives)
        {
            _knownRemovableDrives.Clear();
            try
            {
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.DriveType == DriveType.Removable)
                        _knownRemovableDrives.Add(d.Name);
                }
            }
            catch { }
        }
    }

    private (string? Root, string? Label) FindNewlyAddedDrive()
    {
        lock (_knownRemovableDrives)
        {
            try
            {
                var current = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable).ToList();
                var added = current.FirstOrDefault(d => !_knownRemovableDrives.Contains(d.Name));
                _knownRemovableDrives.Clear();
                foreach (var d in current) _knownRemovableDrives.Add(d.Name);

                if (added != null)
                {
                    string vol = string.Empty;
                    string free = string.Empty;
                    try
                    {
                        if (added.IsReady)
                        {
                            vol = string.IsNullOrWhiteSpace(added.VolumeLabel) ? "Pen Drive" : added.VolumeLabel;
                            double gb = added.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                            free = $" • {gb:0.0} GB livres";
                        }
                    }
                    catch { }
                    string label = string.IsNullOrEmpty(vol) ? $"Unidade USB ({added.Name})" : $"{vol} ({added.Name}{free})";
                    return (added.Name, label);
                }
            }
            catch { }
            return (null, null);
        }
    }

    private string? FindRemovedDrive()
    {
        lock (_knownRemovableDrives)
        {
            try
            {
                var currentSet = DriveInfo.GetDrives()
                    .Where(d => d.DriveType == DriveType.Removable)
                    .Select(d => d.Name)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                string? removed = _knownRemovableDrives.FirstOrDefault(old => !currentSet.Contains(old));
                _knownRemovableDrives.Clear();
                foreach (var name in currentSet) _knownRemovableDrives.Add(name);
                return removed;
            }
            catch { }
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_watcher != null)
            {
                _watcher.Added -= OnDeviceAdded;
                _watcher.Removed -= OnDeviceRemoved;
                _watcher.EnumerationCompleted -= OnEnumerationCompleted;
                if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                    _watcher.Stop();
            }
        }
        catch { }
    }
}


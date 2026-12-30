using System.Management;
using System.Runtime.InteropServices;
using System.Security;

namespace SysTempControl;

/// <summary>Температуры физических дисков из Windows Storage. Все WMI-объекты принадлежат циклу датчиков.</summary>
internal sealed class DiskTemperatureSource(Action<string>? log) : IDisposable
{
    private const string StorageNamespace = @"\\.\root\Microsoft\Windows\Storage";
    private const string Method = "GetStorageReliabilityCounter";
    private const int RetryMs = 15_000;
    private static readonly float[] Thresholds = [30, 40, 50, 60, 69];
    private readonly List<Disk> _disks = [];
    private ManagementClass? _cmdlets;
    private long _retryAt = long.MaxValue;
    private string? _queryError;

    internal IReadOnlyList<SensorReading> Discover()
    {
        var readings = new List<SensorReading>();
        Connect(readings);
        return readings;
    }

    private void Connect(List<SensorReading>? initial = null)
    {
        // При повторном запросе рабочие диски остаются подключёнными.
        _retryAt = long.MaxValue;
        if (_disks.All(disk => disk.Device is null))
        {
            _cmdlets?.Dispose();
            _cmdlets = null;
        }
        try
        {
            var scope = new ManagementScope(StorageNamespace);
            using var search = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk"));
            using var results = search.Get();
            foreach (ManagementObject item in results)
            {
                var retained = false;
                try
                {
                    var disk = initial is null ? FindDisk(item) : Register(item, initial);
                    if (disk is null || disk.Device is not null) continue;
                    _cmdlets ??= new ManagementClass(scope, new ManagementPath("PS_StorageCmdlets"), null);
                    disk.Device = item;
                    retained = true;
                }
                finally
                {
                    if (!retained) item.Dispose();
                }
            }

            if (_disks.Any(disk => disk.Device is null && disk.Key is not null)) ScheduleRetry();
            if (initial is not null) log?.Invoke($"Диски: {initial.Count}");
            _queryError = null;
        }
        catch (Exception error) when (IsProviderError(error))
        {
            ScheduleRetry();
            if (_queryError != error.Message) log?.Invoke($"Диски недоступны: {error.Message}");
            _queryError = error.Message;
        }
    }

    private Disk? Register(ManagementObject item, List<SensorReading> readings)
    {
        var id = item["DeviceId"]?.ToString();
        if (string.IsNullOrEmpty(id) || _disks.Any(disk => disk.Id == id)) return null;

        var name = item["FriendlyName"]?.ToString();
        var disk = new Disk(id, Identity(item));
        _disks.Add(disk);
        readings.Add(new SensorReading
        {
            Id = "disk-" + id,
            DisplayName = string.IsNullOrWhiteSpace(name) ? $"Диск {id}" : name.Trim(),
            ShortName = name?.Contains("NVMe", StringComparison.OrdinalIgnoreCase) == true
                ? "NVMe" : "DSK" + id,
            Group = SensorGroup.Storage,
            Thresholds = Thresholds
        });
        return disk;
    }

    // Номер диска может быть выдан другому накопителю. Не меняем индексы и ID уже показанных строк.
    private Disk? FindDisk(ManagementObject item)
    {
        var key = Identity(item);
        if (key is null) return null;
        Disk? match = null;
        foreach (var disk in _disks)
        {
            if (!string.Equals(disk.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
            if (match is not null) return null; // Неоднозначный серийный номер.
            match = disk;
        }
        return match;
    }

    private static string? Identity(ManagementObject disk)
    {
        var unique = disk["UniqueId"]?.ToString()?.Trim();
        var serial = disk["SerialNumber"]?.ToString()?.Trim();
        if (!string.IsNullOrEmpty(unique) || !string.IsNullOrEmpty(serial)) return $"{unique}|{serial}";
        var objectId = disk["ObjectId"]?.ToString()?.Trim();
        return string.IsNullOrEmpty(objectId) ? null : objectId;
    }

    internal void ReadTemperatures(Span<float?> temperatures)
    {
        temperatures.Clear();
        if (_disks.Count == 0) return;
        if (Environment.TickCount64 >= _retryAt) Connect();
        if (_cmdlets is null) return;
        for (var index = 0; index < _disks.Count; index++)
        {
            var disk = _disks[index];
            if (disk.Device is null) continue;
            try
            {
                using var args = _cmdlets.GetMethodParameters(Method);
                args["PhysicalDisk"] = disk.Device;
                using var result = _cmdlets.InvokeMethod(Method, args, null);
                using var counter = result?["StorageReliabilityCounter"] as ManagementBaseObject;
                if (counter?["Temperature"] is not { } value)
                    throw new InvalidOperationException("Нет данных о температуре диска.");
                temperatures[index] = Convert.ToSingle(value);
                disk.Error = null;
            }
            catch (Exception error) when (IsProviderError(error) || error is FormatException or InvalidCastException or OverflowException)
            {
                disk.Disconnect();
                if (disk.Key is not null) ScheduleRetry();
                if (disk.Error != error.Message) log?.Invoke($"Диск {disk.Id}: {error.Message}");
                disk.Error = error.Message;
            }
        }
    }

    private static bool IsProviderError(Exception error) =>
        error is ManagementException or COMException or UnauthorizedAccessException or SecurityException or InvalidOperationException;

    private void ScheduleRetry() => _retryAt = Math.Min(_retryAt, Environment.TickCount64 + RetryMs);

    public void Dispose()
    {
        foreach (var disk in _disks) disk.Disconnect();
        _cmdlets?.Dispose();
        _cmdlets = null;
    }

    private sealed class Disk(string id, string? key)
    {
        internal readonly string Id = id;
        internal readonly string? Key = key;
        internal ManagementObject? Device;
        internal string? Error;

        internal void Disconnect()
        {
            Device?.Dispose();
            Device = null;
        }
    }
}

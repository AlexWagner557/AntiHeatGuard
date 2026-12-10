using Microsoft.Management.Infrastructure;

namespace SysTempControl;

/// <summary>Диски читаются через Windows Storage CIM. SMART-путь LHM ненадёжен на части NVMe.</summary>
internal sealed class DiskTemperatureSource(Action<string>? log) : IDisposable
{
    private const string StorageNamespace = @"root/Microsoft/Windows/Storage";
    private static readonly float[] Thresholds = [30, 40, 50, 60, 69];

    private readonly Dictionary<string, int> _indices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _diskErrors = new(StringComparer.Ordinal);
    private CimSession? _session;
    private string? _queryError;

    private CimSession Session => _session ??= CimSession.Create(null);

    internal IReadOnlyList<SensorReading> Discover()
    {
        var readings = new List<SensorReading>();
        try
        {
            var disks = Session.QueryInstances(StorageNamespace, "WQL",
                "SELECT DeviceId, FriendlyName FROM MSFT_PhysicalDisk");

            foreach (var disk in disks)
            {
                using var instance = disk;
                var id = DeviceId(instance);
                if (id is null || !_indices.TryAdd(id, readings.Count)) continue;

                var name = instance.CimInstanceProperties["FriendlyName"]?.Value?.ToString();
                readings.Add(new SensorReading
                {
                    Id = "disk-" + id,
                    DisplayName = string.IsNullOrWhiteSpace(name) ? $"Диск {id}" : name.Trim(),
                    ShortName = name?.Contains("NVMe", StringComparison.OrdinalIgnoreCase) == true
                        ? "NVMe" : "DSK" + id,
                    Group = SensorGroup.Storage,
                    Thresholds = Thresholds
                });
            }

            log?.Invoke($"Диски: {readings.Count}");
        }
        catch (Exception error)
        {
            log?.Invoke($"Диски недоступны: {error.GetType().Name}: {error.Message}");
        }

        return readings;
    }

    internal void ReadTemperatures(Span<float?> temperatures)
    {
        if (_indices.Count == 0) return;

        try
        {
            // Вход метода требует экземпляр PhysicalDisk, а не только DeviceId.
            var disks = Session.QueryInstances(StorageNamespace, "WQL", "SELECT * FROM MSFT_PhysicalDisk");
            foreach (var disk in disks)
            {
                using var instance = disk;
                var id = DeviceId(instance);
                if (id is null || !_indices.TryGetValue(id, out var index)) continue;

                temperatures[index] = ReadTemperature(instance, id);
            }

            _queryError = null;
        }
        catch (Exception error)
        {
            var message = $"Ошибка чтения дисков: {error.GetType().Name}: {error.Message}";
            if (_queryError != message)
                log?.Invoke(message);
            _queryError = message;
        }
    }

    private float? ReadTemperature(CimInstance disk, string id)
    {
        try
        {
            using var parameters = new CimMethodParametersCollection
            {
                CimMethodParameter.Create("PhysicalDisk", disk, CimType.Instance, CimFlags.In)
            };
            using var result = Session.InvokeMethod(StorageNamespace, "PS_StorageCmdlets",
                "GetStorageReliabilityCounter", parameters);
            using var counter = result.OutParameters["StorageReliabilityCounter"]?.Value as CimInstance;
            var value = counter?.CimInstanceProperties["Temperature"]?.Value;
            var temperature = value is null ? (float?)null : Convert.ToSingle(value);
            _diskErrors.Remove(id);
            return temperature;
        }
        catch (Exception error) when (error is CimException or FormatException or InvalidCastException or OverflowException)
        {
            if (_diskErrors.GetValueOrDefault(id) != error.Message)
                log?.Invoke($"Диск {id}: {error.Message}");
            _diskErrors[id] = error.Message;
            return null;
        }
    }

    private static string? DeviceId(CimInstance disk) => disk.CimInstanceProperties["DeviceId"]?.Value?.ToString();

    public void Dispose() => _session?.Dispose();
}

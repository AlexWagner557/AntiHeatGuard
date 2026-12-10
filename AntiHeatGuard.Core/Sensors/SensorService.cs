namespace SysTempControl;

/// <summary>Сводит показания LHM и CIM и публикует один завершённый цикл опроса.</summary>
internal sealed class SensorService : IReadingSnapshotSource
{
    private readonly HardwareTemperatureSource _hardware;
    private readonly DiskTemperatureSource _disks;
    private readonly SensorPollLoop _pollLoop;
    private readonly TemperatureSnapshots _snapshots;
    private readonly SensorReading[] _readings;

    internal IReadOnlyList<SensorReading> Readings { get; }
    internal event Action? TemperaturesChanged;

    event Action? IReadingSnapshotSource.Changed
    {
        add => TemperaturesChanged += value;
        remove => TemperaturesChanged -= value;
    }

    /// <summary>Выполняет блокирующее обнаружение оборудования вне UI-потока.</summary>
    internal static Task<SensorService> CreateAsync(Action<string>? log,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => new SensorService(log), cancellationToken);

    internal SensorService(Action<string>? log)
    {
        _hardware = new HardwareTemperatureSource();
        _disks = new DiskTemperatureSource(log);
        _pollLoop = new SensorPollLoop(Update, ReleaseSources, log);
        try
        {
            _readings = _hardware.Readings.Concat(_disks.Discover()).ToArray();
            Readings = Array.AsReadOnly(_readings);
            _snapshots = new TemperatureSnapshots(_readings.Length);
            try
            {
                Update();
                ApplyLatest();
            }
            catch (Exception error)
            {
                log?.Invoke($"Первый опрос: {error.Message}");
            }
        }
        catch
        {
            ReleaseSources();
            throw;
        }
    }

    /// <summary>Запускает единственный фоновый цикл опроса.</summary>
    internal void StartPolling(int intervalMs = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMs);
        if (_readings.Length > 0)
            _pollLoop.Start(intervalMs);
    }

    private void Update()
    {
        var temperatures = _snapshots.SamplingBuffer;
        Array.Clear(temperatures);
        var hardwareCount = _hardware.Readings.Count;
        _hardware.ReadTemperatures(temperatures.AsSpan(0, hardwareCount));
        _disks.ReadTemperatures(temperatures.AsSpan(hardwareCount));
        if (_snapshots.Publish())
            TemperaturesChanged?.Invoke();
    }

    // Вызывается только на UI-потоке. Worker не изменяет SensorReading.
    internal bool ApplyLatest() => _snapshots.ApplyTo(_readings);
    bool IReadingSnapshotSource.ApplyLatest() => ApplyLatest();

    internal Task StopAsync() => _pollLoop.StopAsync();

    private void ReleaseSources()
    {
        try { _hardware.Dispose(); }
        finally { _disks.Dispose(); }
    }
}

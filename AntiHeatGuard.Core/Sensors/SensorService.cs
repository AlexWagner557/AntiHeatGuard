namespace SysTempControl;

/// <summary>Сводит показания LHM и CIM и публикует один завершённый цикл опроса.</summary>
internal sealed class SensorService : ISensorService
{
    private readonly HardwareTemperatureSource _hardware;
    private readonly DiskTemperatureSource _disks;
    private readonly SensorPollLoop _pollLoop;
    private readonly TemperatureSnapshots _snapshots;
    private readonly SensorReading[] _readings;

    public IReadOnlyList<SensorReading> Readings { get; }
    public IReadOnlyList<HardwareDevice> Devices { get; }
    internal EmergencyCooling Emergency { get; }
    internal event Action? TemperaturesChanged;
    // Синхронно на потоке замера, включая неизменившиеся кадры. Пустой кадр — ошибка опроса.
    internal event Action<ReadOnlySpan<float?>, long>? Sampled;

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
            Devices = _hardware.Devices.Concat(_readings
                .Where(reading => reading.Group == SensorGroup.Storage)
                .Select(reading => new HardwareDevice(HardwareKind.Storage, reading.DisplayName)))
                .Distinct().ToArray();
            _snapshots = new TemperatureSnapshots(_readings.Length);
            Emergency = new EmergencyCooling(Readings, log);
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
    public void StartPolling(int intervalMs = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMs);
        if (_readings.Length > 0)
            _pollLoop.Start(intervalMs);
    }

    private void Update()
    {
        var temperatures = _snapshots.SamplingBuffer;
        try
        {
            Array.Clear(temperatures);
            var hardwareCount = _hardware.Readings.Count;
            var hardware = temperatures.AsSpan(0, hardwareCount);
            _hardware.ReadTemperatures(hardware);
            Emergency.CheckForHeat(hardware);
            var disks = temperatures.AsSpan(hardwareCount);
            _disks.ReadTemperatures(disks);
            Emergency.CheckForHeat(disks, hardwareCount);
        }
        catch
        {
            Sampled?.Invoke([], Environment.TickCount64);
            throw;
        }
        var changed = _snapshots.Publish();
        var nowMs = Environment.TickCount64;
        Emergency.CheckRecovery(temperatures, nowMs);
        Sampled?.Invoke(temperatures, nowMs);
        if (changed) TemperaturesChanged?.Invoke();
    }

    // Контроллер читает последний опубликованный снимок, даже когда UI занят.
    public float? LatestTemperature(int index) => _snapshots.Latest(index);

    // Вызывается только на UI-потоке. Worker не изменяет SensorReading.
    public bool ApplyLatest() => _snapshots.ApplyTo(_readings);

    public Task StopAsync() => _pollLoop.StopAsync();

    private void ReleaseSources()
    {
        try { _hardware.Dispose(); }
        finally { _disks.Dispose(); }
    }
}

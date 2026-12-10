namespace SysTempControl;

/// <summary>Координирует источники вентиляторов, фоновый опрос и атомарные снимки.</summary>
internal sealed class FanService : IFanService
{
    private readonly FanHardwareSource? _lhm;
    private readonly MsiFanSource _msi;
    private readonly FanSnapshots _snapshots;
    private readonly FanControlEngine _control;
    private readonly SensorPollLoop _pollLoop;
    private readonly FanReading[] _readings;

    public IReadOnlyList<FanReading> Readings { get; }
    internal event Action? FansChanged;

    event Action? IReadingSnapshotSource.Changed
    {
        add => FansChanged += value;
        remove => FansChanged -= value;
    }

    /// <summary>Выполняет блокирующее обнаружение вентиляторов вне UI-потока.</summary>
    internal static Task<FanService> CreateAsync(Action<string>? log,
        string nameTemplate = "Вентилятор {0}", CancellationToken cancellationToken = default) =>
        Task.Run(() => new FanService(log, nameTemplate), cancellationToken);

    internal FanService(Action<string>? log, string nameTemplate = "Вентилятор {0}")
    {
        try { _lhm = new FanHardwareSource(); }
        catch (Exception error)
        {
            log?.Invoke($"Вентиляторы через LHM недоступны: {error.Message}");
            _lhm = null;
        }

        _msi = new MsiFanSource(log, nameTemplate);
        var controller = new MsiFanController(log);
        _readings = (_lhm?.Readings ?? Enumerable.Empty<FanReading>())
            .Concat(_msi.Readings).ToArray();
        Readings = Array.AsReadOnly(_readings);
        _snapshots = new FanSnapshots(_readings.Length);
        _control = new FanControlEngine(_readings, new FanControlBackend(_lhm, _msi, controller),
            (index, percent) => _snapshots.SamplingPercentBuffer[index] = percent, log);
        _pollLoop = new SensorPollLoop(Update, ReleaseSources, log);
        try
        {
            Update();
            ApplyLatest();
        }
        catch (Exception error)
        {
            log?.Invoke($"Первый опрос вентиляторов: {error.Message}");
        }
    }

    public void StartPolling(int intervalMs = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMs);
        if (_readings.Length > 0) _pollLoop.Start(intervalMs);
    }

    public void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf) =>
        _control.Configure(rules, temperatureOf);

    public void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds) =>
        _control.SetStaticSpeeds(speeds);

    // Вызывается только на UI-потоке. Worker не изменяет FanReading.
    public bool ApplyLatest() => _snapshots.ApplyTo(_readings);

    public Task StopAsync() => _pollLoop.StopAsync();

    private void Update()
    {
        var rpms = _snapshots.SamplingBuffer;
        Array.Clear(rpms);
        var lhmCount = _lhm?.Readings.Count ?? 0;
        if (lhmCount > 0) _lhm!.ReadRpms(rpms.AsSpan(0, lhmCount));
        _msi.ReadRpms(rpms.AsSpan(lhmCount));

        _control.Update(DateTime.Now);
        if (_snapshots.Publish()) FansChanged?.Invoke();
    }

    private void ReleaseSources()
    {
        try { _control.ReleaseControls(); }
        finally { _lhm?.Dispose(); }
    }
}

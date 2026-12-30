namespace SysTempControl;

/// <summary>Координирует источники вентиляторов, фоновый опрос и атомарные снимки.</summary>
internal sealed class FanService : IFanService
{
    private readonly FanHardwareSource? _lhm;
    private readonly MsiAcpiWmi _wmi = new();
    private readonly MsiFanSource _msi;
    private readonly FanSnapshots _snapshots;
    private readonly FanControlEngine _control;
    private readonly EmergencyCooling? _emergency;
    private Action? _pendingRules;
    private Action? _pendingSpeeds;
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
    internal static Task<FanService> CreateAsync(EmergencyCooling emergency, Action<string>? log,
        string nameTemplate = "Вентилятор {0}", CancellationToken cancellationToken = default) =>
        Task.Run(() => new FanService(emergency, log, nameTemplate), cancellationToken);

    internal FanService(EmergencyCooling? emergency, Action<string>? log, string nameTemplate = "Вентилятор {0}")
    {
        _emergency = emergency;
        try { _lhm = new FanHardwareSource(); }
        catch (Exception error)
        {
            log?.Invoke($"Вентиляторы через LHM недоступны: {error.Message}");
            _lhm = null;
        }

        try
        {
            _msi = new MsiFanSource(_wmi, log, nameTemplate);
            var controller = new MsiFanController(_wmi, log);
            _readings = (_lhm?.Readings ?? Enumerable.Empty<FanReading>())
                .Concat(_msi.Readings).ToArray();
            Readings = Array.AsReadOnly(_readings);
            _snapshots = new FanSnapshots(_readings.Length);
            _control = new FanControlEngine(_readings, new FanControlBackend(_lhm, _msi, controller),
                (index, percent) => _snapshots.SamplingPercentBuffer[index] = percent, log,
                _msi.Readings.Count == 2 ? MsiCoolerBoost.Create(_wmi, log) : null);
            _pollLoop = new SensorPollLoop(Update, ReleaseSources, log);
        }
        catch
        {
            DisposeSources();
            throw;
        }

        try
        {
            ReadRpms();
            _snapshots.Publish();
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
        if (_readings.Length == 0) return;
        _pollLoop.Start(intervalMs);
        if (_emergency is null) return;
        _emergency.Changed += _pollLoop.RequestUpdate;
        if (_emergency.IsActive) _pollLoop.RequestUpdate();
    }

    public void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf)
    {
        // UI редактирует исходные правила. Состояние управления меняет только поток опроса.
        var snapshot = rules.Select(rule => rule.Clone()).ToArray();
        Interlocked.Exchange(ref _pendingRules, () => _control.Configure(snapshot, temperatureOf));
    }

    public void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds)
    {
        var snapshot = speeds is null ? null : new Dictionary<string, int>(speeds);
        Interlocked.Exchange(ref _pendingSpeeds, () => _control.SetStaticSpeeds(snapshot));
    }

    // Вызывается только на UI-потоке. Worker не изменяет FanReading.
    public bool ApplyLatest() => _snapshots.ApplyTo(_readings);

    public Task StopAsync()
    {
        if (_emergency is not null) _emergency.Changed -= _pollLoop.RequestUpdate;
        return _pollLoop.StopAsync();
    }

    private void Update()
    {
        Interlocked.Exchange(ref _pendingRules, null)?.Invoke();
        Interlocked.Exchange(ref _pendingSpeeds, null)?.Invoke();
        _control.Update(DateTime.UtcNow, _emergency?.IsActive == true);
        ReadRpms();
        _control.RecordEmergencyRpms(_snapshots.SamplingBuffer);
        if (_snapshots.Publish()) FansChanged?.Invoke();
    }

    private void ReadRpms()
    {
        var rpms = _snapshots.SamplingBuffer;
        Array.Clear(rpms);
        var lhmCount = _lhm?.Readings.Count ?? 0;
        if (lhmCount > 0) _lhm!.ReadRpms(rpms.AsSpan(0, lhmCount));
        _msi.ReadRpms(rpms.AsSpan(lhmCount));
    }

    private void ReleaseSources()
    {
        try { _control.ReleaseControls(); }
        finally { DisposeSources(); }
    }

    private void DisposeSources()
    {
        try { _wmi.Dispose(); }
        finally { _lhm?.Dispose(); }
    }
}

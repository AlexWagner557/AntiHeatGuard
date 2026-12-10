namespace SysTempControl;

/// <summary>
/// Сводит источники вентиляторов (LibreHardwareMonitor и MSI ACPI WMI),
/// гоняет движки правил и применяет решения через контроллеры.
/// Записи в контроллер идут с гистерезисом: только при смене процента
/// или переходе усиление/покой — EC не перегружается.
/// </summary>
internal sealed class FanService : IReadingSnapshotSource
{
    private readonly FanHardwareSource? _lhm;
    private readonly MsiFanSource _msi;
    private readonly MsiFanController _msiController;
    private readonly SensorPollLoop _pollLoop;
    private readonly FanSnapshots _snapshots;
    private readonly FanReading[] _readings;
    private readonly Action<string>? _log;
    private FanRuntime[] _runtimes = [];
    private FanRuntime[] _staticRuntimes = [];
    private Dictionary<string, int>? _staticSpeeds;
    private Func<string, float?> _temperatureOf = _ => null;

    internal IReadOnlyList<FanReading> Readings { get; }
    internal event Action? FansChanged;

    event Action? IReadingSnapshotSource.Changed
    {
        add => FansChanged += value;
        remove => FansChanged -= value;
    }

    internal FanService(Action<string>? log, string nameTemplate = "Вентилятор {0}")
    {
        _log = log;
        try { _lhm = new FanHardwareSource(); }
        catch (Exception error)
        {
            log?.Invoke($"Вентиляторы через LHM недоступны: {error.Message}");
            _lhm = null;
        }

        _msi = new MsiFanSource(log, nameTemplate);
        _msiController = new MsiFanController(log);
        _readings = (_lhm?.Readings ?? Enumerable.Empty<FanReading>())
            .Concat(_msi.Readings).ToArray();
        Readings = Array.AsReadOnly(_readings);
        _snapshots = new FanSnapshots(_readings.Length);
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

    internal void StartPolling(int intervalMs = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMs);
        if (_readings.Length > 0)
            _pollLoop.Start(intervalMs);
    }

    /// <summary>Подключает правила и источник температур; вызывается на UI-потоке до старта опроса.</summary>
    internal void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf)
    {
        _temperatureOf = temperatureOf;
        var runtimes = new List<FanRuntime>();
        foreach (var rule in rules)
        {
            var index = Array.FindIndex(_readings, reading => reading.Id == rule.FanId);
            if (index < 0)
            {
                _log?.Invoke($"Правило без вентилятора: {rule.FanId}");
                continue;
            }

            var fan = _readings[index];
            runtimes.Add(new FanRuntime
            {
                Rule = rule,
                Engine = new FanRuleEngine(rule),
                Fan = fan,
                Index = index,
                FanNumber = _msi.FanNumberOf(fan)
            });
        }
        _runtimes = runtimes.ToArray();
        _staticRuntimes = _readings
            .Select((fan, index) => (fan, index))
            .Where(item => item.fan.Controllable)
            .Select(item => new FanRuntime
            {
                Fan = item.fan,
                Index = item.index,
                FanNumber = _msi.FanNumberOf(item.fan)
            })
            .ToArray();
        ApplyStaticTargets();
    }

    /// <summary>
    /// Задаёт статические скорости (FanId → процент); null или пусто — статика выключена.
    /// Статический режим приоритетнее температурных правил и держит процент постоянно.
    /// </summary>
    internal void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds)
    {
        _staticSpeeds = speeds is { Count: > 0 }
            ? new Dictionary<string, int>(speeds, StringComparer.Ordinal)
            : null;
        ApplyStaticTargets();
    }

    private void ApplyStaticTargets()
    {
        foreach (var runtime in _staticRuntimes)
        {
            runtime.StaticPercent = _staticSpeeds is not null
                && _staticSpeeds.TryGetValue(runtime.Fan.Id, out var percent)
                ? percent
                : null;
        }
    }

    private bool StaticallyControlled(string fanId) =>
        _staticSpeeds is not null && _staticSpeeds.ContainsKey(fanId);

    // Вызывается только на UI-потоке. Worker не изменяет FanReading.
    internal bool ApplyLatest() => _snapshots.ApplyTo(_readings);
    bool IReadingSnapshotSource.ApplyLatest() => ApplyLatest();

    internal Task StopAsync() => _pollLoop.StopAsync();

    private void Update()
    {
        var rpms = _snapshots.SamplingBuffer;
        Array.Clear(rpms);
        var lhmCount = _lhm?.Readings.Count ?? 0;
        if (lhmCount > 0)
            _lhm!.ReadRpms(rpms.AsSpan(0, lhmCount));
        _msi.ReadRpms(rpms.AsSpan(lhmCount));

        var now = DateTime.Now;
        foreach (var runtime in _runtimes)
        {
            if (runtime.Rule is null || runtime.Engine is null) continue;

            // Статический режим важнее: правило молчит, управление уже отдано фиксированной скорости.
            if (StaticallyControlled(runtime.Fan.Id))
            {
                if (runtime.Controlling) ReleaseControl(runtime);
                continue;
            }

            if (!runtime.Rule.Enabled)
            {
                if (runtime.Controlling) ReleaseControl(runtime);
                continue;
            }

            var temperature = _temperatureOf(runtime.Rule.SensorId);
            var decision = runtime.Engine.Evaluate(now, temperature);
            ApplyDecision(runtime, decision);
        }

        foreach (var runtime in _staticRuntimes)
        {
            if (runtime.StaticPercent is not { } percent)
            {
                if (runtime.Controlling) ReleaseControl(runtime);
                continue;
            }

            ApplyDecision(runtime, new FanDecision(FanPhase.Boost, true, percent));
        }

        if (_snapshots.Publish())
            FansChanged?.Invoke();
    }

    private void ApplyDecision(FanRuntime runtime, FanDecision decision)
    {
        if (!decision.ApplyControl)
        {
            if (runtime.Controlling) ReleaseControl(runtime);
            return;
        }

        var percent = (int)Math.Round(decision.Percent);
        if (runtime.Controlling && Math.Abs(percent - runtime.LastPercent) < 2) return;

        if (TryApply(runtime, percent, out var error))
        {
            runtime.Controlling = true;
            runtime.LastPercent = percent;
            _snapshots.SamplingPercentBuffer[runtime.Index] = percent;
        }
        else
        {
            _log?.Invoke($"Вентилятор {runtime.Fan.DisplayName}: {error}");
        }
    }

    private void ReleaseControl(FanRuntime runtime)
    {
        string error;
        bool released;
        if (runtime.FanNumber > 0)
        {
            // Флаг кривой общий: снимаем, только если никто из MSI-вентиляторов больше не усилен.
            var others = _runtimes.Any(other =>
                    other != runtime && other.Controlling && other.FanNumber > 0)
                || _staticRuntimes.Any(other =>
                    other != runtime && other.Controlling && other.FanNumber > 0);
            if (others)
            {
                released = true;
                error = "";
            }
            else
            {
                released = _msiController.Release(out error);
            }
        }
        else
        {
            released = _lhm is not null && _lhm.RestoreDefault(runtime.Fan);
            error = released ? "" : "контрол недоступен";
        }

        runtime.Controlling = false;
        _snapshots.SamplingPercentBuffer[runtime.Index] = null;
        if (!released)
            _log?.Invoke($"Вентилятор {runtime.Fan.DisplayName}: не отпущен: {error}");
    }

    private bool TryApply(FanRuntime runtime, int percent, out string error)
    {
        if (runtime.FanNumber > 0)
            return _msiController.ApplyPercent(runtime.FanNumber, percent, out error);
        error = _lhm is null
            ? "источник LHM недоступен"
            : _lhm.TrySetPercent(runtime.Fan, percent) ? "" : "контрол недоступен";
        return error.Length == 0;
    }

    private void ReleaseSources()
    {
        foreach (var runtime in _runtimes)
            if (runtime.Controlling)
                ReleaseControl(runtime);
        foreach (var runtime in _staticRuntimes)
            if (runtime.Controlling)
                ReleaseControl(runtime);
        _lhm?.Dispose();
    }

    private sealed class FanRuntime
    {
        internal FanRule? Rule;
        internal FanRuleEngine? Engine;
        internal required FanReading Fan;
        internal int Index;
        internal int FanNumber = -1;
        internal bool Controlling;
        internal int LastPercent;
        internal int? StaticPercent;
    }
}

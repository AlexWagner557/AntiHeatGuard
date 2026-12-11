namespace SysTempControl;

/// <summary>Исполняет динамические и статические режимы, не владея циклом опроса.</summary>
internal sealed class FanControlEngine
{
    private readonly FanReading[] _readings;
    private readonly IFanControlBackend _backend;
    private readonly Action<int, float?> _publishPercent;
    private readonly Action<string>? _log;
    private FanRuntime[] _runtimes = [];
    private FanRuntime[] _staticRuntimes = [];
    private Dictionary<string, int>? _staticSpeeds;
    private Func<string, float?> _temperatureOf = _ => null;

    internal FanControlEngine(IReadOnlyList<FanReading> readings, IFanControlBackend backend,
        Action<int, float?> publishPercent, Action<string>? log)
    {
        _readings = readings.ToArray();
        _backend = backend;
        _publishPercent = publishPercent;
        _log = log;
    }

    internal void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf)
    {
        _temperatureOf = temperatureOf;
        var previousRuntimes = _runtimes;
        var previousStaticRuntimes = _staticRuntimes;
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
            var previous = previousRuntimes.FirstOrDefault(item => item.Fan.Id == fan.Id);
            runtimes.Add(new FanRuntime
            {
                Rule = rule,
                Engine = new FanRuleEngine(rule),
                Fan = fan,
                Index = index,
                FanNumber = _backend.FanNumberOf(fan),
                Controlling = previous?.Controlling ?? false,
                LastPercent = previous?.LastPercent ?? 0
            });
        }

        _runtimes = runtimes.ToArray();
        _staticRuntimes = _readings
            .Select((fan, index) => (fan, index))
            .Where(item => item.fan.Controllable)
            .Select(item =>
            {
                var previous = previousStaticRuntimes.FirstOrDefault(runtime => runtime.Fan.Id == item.fan.Id);
                return new FanRuntime
                {
                    Fan = item.fan,
                    Index = item.index,
                    FanNumber = _backend.FanNumberOf(item.fan),
                    Controlling = previous?.Controlling ?? false,
                    LastPercent = previous?.LastPercent ?? 0
                };
            })
            .ToArray();
        ApplyStaticTargets();
    }

    internal void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds)
    {
        _staticSpeeds = speeds is { Count: > 0 }
            ? new Dictionary<string, int>(speeds, StringComparer.Ordinal)
            : null;
        ApplyStaticTargets();
    }

    internal void Update(DateTime now)
    {
        foreach (var runtime in _runtimes)
        {
            if (runtime.Rule is null || runtime.Engine is null) continue;
            if (StaticallyControlled(runtime.Fan.Id))
            {
                if (runtime.Controlling) ReleaseControl(runtime);
                continue;
            }

            if (!runtime.Rule.Enabled)
            {
                runtime.Engine.Reset();
                ApplyDecision(runtime, new FanDecision(FanPhase.Idle,
                    runtime.Rule.BaselinePercent > 0, runtime.Rule.BaselinePercent));
                continue;
            }

            var temperature = _temperatureOf(runtime.Rule.SensorId);
            ApplyDecision(runtime, runtime.Engine.Evaluate(now, temperature));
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
    }

    internal void ReleaseControls()
    {
        foreach (var runtime in _runtimes)
            if (runtime.Controlling) ReleaseControl(runtime);
        foreach (var runtime in _staticRuntimes)
            if (runtime.Controlling) ReleaseControl(runtime);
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

    private void ApplyDecision(FanRuntime runtime, FanDecision decision)
    {
        if (!decision.ApplyControl)
        {
            if (runtime.Controlling) ReleaseControl(runtime);
            return;
        }

        var percent = (int)Math.Round(decision.Percent);
        if (runtime.Controlling && percent == runtime.LastPercent) return;
        if (_backend.TryApply(runtime.Fan, runtime.FanNumber, percent, out var error))
        {
            runtime.Controlling = true;
            runtime.LastPercent = percent;
            _publishPercent(runtime.Index, percent);
        }
        else _log?.Invoke($"Вентилятор {runtime.Fan.DisplayName}: {error}");
    }

    private void ReleaseControl(FanRuntime runtime)
    {
        string error;
        bool released;
        if (runtime.FanNumber > 0)
        {
            var others = _runtimes.Any(other =>
                    other != runtime && other.Controlling && other.FanNumber > 0)
                || _staticRuntimes.Any(other =>
                    other != runtime && other.Controlling && other.FanNumber > 0);
            if (others)
            {
                released = true;
                error = "";
            }
            else released = _backend.ReleaseMsi(out error);
        }
        else
        {
            released = _backend.ReleaseLhm(runtime.Fan);
            error = released ? "" : "контрол недоступен";
        }

        runtime.Controlling = false;
        var sameFanControlled = _runtimes.Any(other =>
                other != runtime && other.Index == runtime.Index && other.Controlling)
            || _staticRuntimes.Any(other =>
                other != runtime && other.Index == runtime.Index && other.Controlling);
        if (!sameFanControlled) _publishPercent(runtime.Index, null);
        if (!released) _log?.Invoke($"Вентилятор {runtime.Fan.DisplayName}: не отпущен: {error}");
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

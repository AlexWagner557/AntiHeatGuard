namespace SysTempControl;

/// <summary>Один владелец управления каждым вентилятором. Приоритет у аварийного охлаждения.</summary>
internal sealed class FanControlEngine
{
    private readonly IFanControlBackend _backend;
    private readonly MsiCoolerBoost? _boost;
    private readonly Action<int, float?> _publishPercent;
    private readonly Action<string>? _log;
    private readonly FanRuntime[] _fans;
    private Func<string, float?> _temperatureOf = _ => null;
    private bool _emergency;

    internal FanControlEngine(IReadOnlyList<FanReading> readings, IFanControlBackend backend,
        Action<int, float?> publishPercent, Action<string>? log, MsiCoolerBoost? boost = null)
    {
        _backend = backend;
        _boost = boost;
        _publishPercent = publishPercent;
        _log = log;
        _fans = readings.Select((fan, index) => (fan, index))
            .Where(item => item.fan.Controllable)
            .Select(item => new FanRuntime(item.fan, item.index, backend.FanNumberOf(item.fan)))
            .ToArray();
    }

    internal void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf)
    {
        _temperatureOf = temperatureOf;
        foreach (var fan in _fans)
        {
            fan.Rule = rules.FirstOrDefault(rule => rule.FanId == fan.Reading.Id);
            fan.Engine = fan.Rule is null ? null : new FanRuleEngine(fan.Rule);
        }
        foreach (var rule in rules)
            if (!_fans.Any(fan => fan.Reading.Id == rule.FanId))
                _log?.Invoke($"Правило без управляемого вентилятора: {rule.FanId}");
    }

    internal void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds)
    {
        foreach (var fan in _fans)
            fan.StaticPercent = speeds is not null && speeds.TryGetValue(fan.Reading.Id, out var value)
                ? value : null;
    }

    internal void Update(DateTime now, bool emergency = false)
    {
        var returning = _emergency && !emergency;
        if (returning) ReportEmergencyRpms();
        _emergency = emergency;
        var boosting = emergency && _boost?.TryEnable() == true;
        foreach (var fan in _fans)
        {
            try
            {
                // Cooler Boost действует на оба вентилятора MSI поверх текущих кривых.
                if (boosting && fan.Number > 0) continue;
                var target = emergency ? 100 : ProfileTarget(fan, now, returning);
                if (target is { } percent) Apply(fan, percent);
                else if (fan.NeedsRelease) ReleaseControl(fan);
            }
            catch (Exception error)
            {
                // Сбой одного контроллера не должен мешать включению остальных.
                _log?.Invoke($"Вентилятор {fan.Reading.DisplayName}: {error.Message}");
            }
        }

        // Сначала готовим актуальные кривые под Boost, затем снимаем его.
        if (!emergency && _boost?.TryRestore() == false) boosting = true;
        foreach (var fan in _fans)
            Publish(fan, boosting && fan.Number > 0 ? 100 : fan.LastPercent);
    }

    private void Publish(FanRuntime fan, int? percent)
    {
        if (fan.PublishedPercent == percent) return;
        fan.PublishedPercent = percent;
        _publishPercent(fan.Index, percent);
    }

    private int? ProfileTarget(FanRuntime fan, DateTime now, bool returning)
    {
        if (fan.StaticPercent.HasValue) return fan.StaticPercent;
        if (fan.Rule is not { } rule || fan.Engine is not { } engine) return null;
        if (!rule.Enabled)
        {
            engine.Reset();
            return rule.BaselinePercent > 0 ? (int)Math.Round(rule.BaselinePercent) : null;
        }

        var temperature = _temperatureOf(rule.SensorId);
        if (returning && fan.PublishedPercent == 100)
            engine.ResumeAfterEmergency(now, temperature);
        var decision = engine.Evaluate(now, temperature);
        return decision.ApplyControl ? (int)Math.Round(decision.Percent) : null;
    }

    private void Apply(FanRuntime fan, int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (fan.LastPercent == percent) return;
        // Потеря подтверждения не означает, что контроллер не получил команду.
        fan.NeedsRelease = true;
        fan.LastPercent = null;
        if (!_backend.TryApply(fan.Reading, fan.Number, percent, out var error))
        {
            _log?.Invoke($"Вентилятор {fan.Reading.DisplayName}: {error}");
            return;
        }

        fan.LastPercent = percent;
    }

    internal void RecordEmergencyRpms(ReadOnlySpan<float?> rpms)
    {
        if (!_emergency || _log is null) return;
        foreach (var fan in _fans)
        {
            if (rpms[fan.Index] is not { } rpm || !float.IsFinite(rpm) || rpm < 0) continue;
            if (fan.PeakRpm is null || rpm > fan.PeakRpm) fan.PeakRpm = rpm;
        }
    }

    private void ReportEmergencyRpms()
    {
        foreach (var fan in _fans)
        {
            if (_log is not null)
            {
                var peak = fan.PeakRpm is { } rpm ? $"{rpm:F0} об/мин" : "нет показаний";
                _log($"Аварийное охлаждение: {fan.Reading.DisplayName}, максимум по тахометру: {peak}");
            }
            fan.PeakRpm = null;
        }
    }

    internal void ReleaseControls()
    {
        if (_emergency) ReportEmergencyRpms();
        _emergency = false;
        var restored = true;
        try
        {
            for (var attempt = 0; attempt < 3 && _fans.Any(fan => fan.NeedsRelease); attempt++)
            {
                var visitedMsi = false;
                foreach (var fan in _fans)
                {
                    if (!fan.NeedsRelease || (fan.Number > 0 && visitedMsi)) continue;
                    if (fan.Number > 0) visitedMsi = true;
                    try { ReleaseControl(fan, releaseAllMsi: true); }
                    catch (Exception error) { _log?.Invoke($"Возврат управления {fan.Reading.DisplayName}: {error.Message}"); }
                }
            }
            foreach (var fan in _fans)
            {
                restored &= !fan.NeedsRelease;
                Publish(fan, fan.LastPercent);
            }
        }
        finally
        {
            if (_boost?.RestoreOnExit() == false) restored = false;
        }
        if (!restored) throw new InvalidOperationException("Не подтверждён возврат управления вентиляторами.");
    }

    private void ReleaseControl(FanRuntime fan, bool releaseAllMsi = false)
    {
        if (fan.Number > 0)
        {
            // MSI использует общий флаг пользовательских кривых.
            var others = !releaseAllMsi && _fans.Any(other => other != fan && other.Number > 0 && other.NeedsRelease);
            var success = others
                ? _backend.ReleaseMsiCurve(fan.Number, out var error)
                : _backend.ReleaseMsi(out error);
            if (!success)
            {
                _log?.Invoke($"Вентилятор {fan.Reading.DisplayName}: не отпущен: {error}");
                return;
            }
            if (releaseAllMsi)
            {
                foreach (var other in _fans)
                    if (other.Number > 0) other.Released();
                return;
            }
        }
        else if (!_backend.ReleaseLhm(fan.Reading))
        {
            _log?.Invoke($"Вентилятор {fan.Reading.DisplayName}: контрол недоступен");
            return;
        }

        fan.Released();
    }

    private sealed class FanRuntime(FanReading reading, int index, int number)
    {
        internal readonly FanReading Reading = reading;
        internal readonly int Index = index;
        internal readonly int Number = number;
        internal FanRule? Rule;
        internal FanRuleEngine? Engine;
        internal bool NeedsRelease;
        internal int? LastPercent;
        internal int? PublishedPercent;
        internal int? StaticPercent;
        internal float? PeakRpm;

        internal void Released()
        {
            NeedsRelease = false;
            LastPercent = null;
        }
    }
}

namespace SysTempControl;

/// <summary>Фаза работы правила: покой → наблюдение за превышением → усиление → охлаждение.</summary>
public enum FanPhase
{
    Idle,
    Arming,
    Boost,
    Cooling
}

/// <summary>
/// Решение движка на текущий тик опроса: применять ли программное управление
/// и с каким процентом скорости.
/// </summary>
public sealed record FanDecision(FanPhase Phase, bool ApplyControl, float Percent);

/// <summary>
/// Автомат фаз одного правила вентилятора. Кратковременные всплески температуры
/// (короче ArmSeconds) игнорируются; после падения ниже порога усиление удерживается
/// ReleaseSeconds секунд и отпускается. В фазе Boost процент растёт линейно
/// от MinPercent на пороге до MaxPercent на FullSpeedTemp.
/// В покое действует BaselinePercent: если он больше нуля, вентилятор держит
/// эту скорость, иначе управление возвращается заводскому автомату.
/// Чистая логика без железа — таймеры и температуру подаёт вызывающий код.
/// </summary>
public sealed class FanRuleEngine(FanRule rule)
{
    private FanPhase _phase = FanPhase.Idle;
    private DateTime _hotSince;
    private DateTime _coolSince;
    private float _heldPercent;

    internal FanPhase Phase => _phase;

    internal FanDecision Evaluate(DateTime now, float? temperature)
    {
        var hot = temperature is { } value && value >= rule.EnterTemp;
        switch (_phase)
        {
            case FanPhase.Idle:
                if (hot)
                {
                    _phase = FanPhase.Arming;
                    _hotSince = now;
                }
                return Rest();

            case FanPhase.Arming:
                if (!hot)
                {
                    _phase = FanPhase.Idle;
                    return Rest();
                }
                if (now - _hotSince >= TimeSpan.FromSeconds(rule.ArmSeconds))
                {
                    _phase = FanPhase.Boost;
                    return Decide(applyControl: true, percent: Ramp(temperature!.Value));
                }
                return Rest();

            case FanPhase.Boost:
                var percent = Ramp(temperature ?? rule.EnterTemp);
                if (!hot)
                {
                    _phase = FanPhase.Cooling;
                    _coolSince = now;
                    _heldPercent = percent;
                }
                return Decide(applyControl: true, percent);

            case FanPhase.Cooling:
                if (hot)
                {
                    _phase = FanPhase.Boost;
                    return Decide(applyControl: true, percent: Ramp(temperature!.Value));
                }
                if (now - _coolSince >= TimeSpan.FromSeconds(rule.ReleaseSeconds))
                {
                    _phase = FanPhase.Idle;
                    return Rest();
                }
                return Decide(applyControl: true, percent: _heldPercent);

            default:
                _phase = FanPhase.Idle;
                return Rest();
        }
    }

    /// <summary>Сброс в покой: вызывающий код обязан вернуть вентилятору заводское управление.</summary>
    internal void Reset()
    {
        _phase = FanPhase.Idle;
        _heldPercent = 0;
    }

    /// <summary>Линейная рампа MinPercent → MaxPercent между EnterTemp и FullSpeedTemp.</summary>
    internal float Ramp(float temperature)
    {
        var range = rule.FullSpeedTemp - rule.EnterTemp;
        if (range <= 0) return rule.MaxPercent;
        var fraction = Math.Clamp((temperature - rule.EnterTemp) / range, 0, 1);
        return rule.MinPercent + (rule.MaxPercent - rule.MinPercent) * fraction;
    }

    /// <summary>Решение «покой»: базовая скорость, если задана, иначе заводской автомат.</summary>
    private FanDecision Rest() =>
        rule.BaselinePercent > 0
            ? Decide(applyControl: true, percent: rule.BaselinePercent)
            : Decide(applyControl: false, percent: 0);

    private FanDecision Decide(bool applyControl, float percent) => new(_phase, applyControl, percent);
}

namespace SysTempControl;

/// <summary>Фаза работы правила: покой, проверки температуры, усиление, удержание и плавный возврат.</summary>
public enum FanPhase
{
    Idle,
    Arming,
    Boost,
    DropCheck,
    Cooling,
    RampingDown
}

/// <summary>Решение движка: применять ли программное управление и с каким процентом скорости.</summary>
public sealed record FanDecision(FanPhase Phase, bool ApplyControl, float Percent);

/// <summary>
/// Автомат одного вентилятора без обращения к железу. Устойчивый нагрев запускает
/// easing-переход к температурной цели; устойчивое падение сначала подтверждается,
/// затем выдерживается пауза и выполняется плавный возврат к базовой скорости.
/// </summary>
public sealed class FanRuleEngine
{
    private readonly FanRule _rule;
    private FanPhase _phase = FanPhase.Idle;
    private DateTime _hotSince;
    private DateTime _dropSince;
    private DateTime _coolSince;
    private DateTime _transitionStarted;
    private float _currentPercent;
    private float _heldPercent;
    private float _transitionFrom;
    private float _transitionTarget;
    private int _transitionSeconds;
    private bool _transitioning;

    public FanRuleEngine(FanRule rule)
    {
        _rule = rule;
        _currentPercent = rule.BaselinePercent;
    }

    internal FanPhase Phase => _phase;

    internal FanDecision Evaluate(DateTime now, float? temperature)
    {
        var hot = temperature is { } value && value >= _rule.EnterTemp;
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
                    Reset();
                    return Rest();
                }
                if (now - _hotSince >= TimeSpan.FromSeconds(_rule.ArmSeconds))
                {
                    _phase = FanPhase.Boost;
                    return BoostAt(now, temperature!.Value);
                }
                return Rest();

            case FanPhase.Boost:
                if (!hot)
                {
                    UpdateTransition(now);
                    _heldPercent = _currentPercent;
                    _transitioning = false;
                    if (_rule.DropConfirmSeconds > 0)
                    {
                        _phase = FanPhase.DropCheck;
                        _dropSince = now;
                        return Hold();
                    }
                    BeginCooling(now);
                    return CoolingAt(now);
                }
                return BoostAt(now, temperature!.Value);

            case FanPhase.DropCheck:
                if (hot)
                {
                    _phase = FanPhase.Boost;
                    return BoostAt(now, temperature!.Value);
                }
                if (now - _dropSince >= TimeSpan.FromSeconds(_rule.DropConfirmSeconds))
                    BeginCooling(now);
                return CoolingAt(now);

            case FanPhase.Cooling:
                return CoolingAt(now, temperature, hot);

            case FanPhase.RampingDown:
                if (hot)
                {
                    _phase = FanPhase.Boost;
                    return BoostAt(now, temperature!.Value);
                }
                var ramping = TransitionDecision(FanPhase.RampingDown, now);
                if (_transitioning) return ramping;
                _phase = FanPhase.Idle;
                return Rest();

            default:
                Reset();
                return Rest();
        }
    }

    /// <summary>Сброс накопленных фаз, задержек и переходов в исходное состояние покоя.</summary>
    internal void Reset()
    {
        _phase = FanPhase.Idle;
        _heldPercent = 0;
        _currentPercent = _rule.BaselinePercent;
        _transitioning = false;
    }

    /// <summary>Температурная цель MinPercent → MaxPercent между EnterTemp и FullSpeedTemp.</summary>
    internal float Ramp(float temperature)
    {
        var range = _rule.FullSpeedTemp - _rule.EnterTemp;
        if (range <= 0) return _rule.MaxPercent;
        var fraction = Math.Clamp((temperature - _rule.EnterTemp) / range, 0, 1);
        return _rule.MinPercent + (_rule.MaxPercent - _rule.MinPercent) * fraction;
    }

    private FanDecision BoostAt(DateTime now, float temperature)
    {
        UpdateTransition(now);
        var target = Math.Clamp(Ramp(temperature), 0, 100);
        if (!_transitioning && Math.Abs(target - _currentPercent) >= 0.01f)
            StartTransition(now, target, _rule.RampUpSeconds);
        else if (_transitioning && Math.Abs(target - _transitionTarget) >= 0.01f)
            StartTransition(now, target, _rule.RampUpSeconds);
        return TransitionDecision(FanPhase.Boost, now);
    }

    private FanDecision CoolingAt(DateTime now, float? temperature = null, bool hot = false)
    {
        if (hot)
        {
            _phase = FanPhase.Boost;
            return BoostAt(now, temperature!.Value);
        }
        if (_phase == FanPhase.Cooling
            && now - _coolSince >= TimeSpan.FromSeconds(_rule.ReleaseSeconds))
        {
            _phase = FanPhase.RampingDown;
            StartTransition(now, Math.Clamp(_rule.BaselinePercent, 0, 100), _rule.RampDownSeconds);
            var decision = TransitionDecision(FanPhase.RampingDown, now);
            if (_transitioning) return decision;
            _phase = FanPhase.Idle;
            return Rest();
        }
        return Hold();
    }

    private void BeginCooling(DateTime now)
    {
        _phase = FanPhase.Cooling;
        _coolSince = now;
        _heldPercent = _currentPercent;
        _transitioning = false;
    }

    private void StartTransition(DateTime now, float target, int seconds)
    {
        _transitionStarted = now;
        _transitionFrom = _currentPercent;
        _transitionTarget = target;
        _transitionSeconds = Math.Max(0, seconds);
        _transitioning = true;
        if (_transitionSeconds == 0 || Math.Abs(_transitionTarget - _transitionFrom) < 0.01f)
        {
            _currentPercent = _transitionTarget;
            _transitioning = false;
        }
    }

    private FanDecision TransitionDecision(FanPhase phase, DateTime now)
    {
        UpdateTransition(now);
        return new FanDecision(phase, true, _currentPercent);
    }

    private void UpdateTransition(DateTime now)
    {
        if (!_transitioning) return;
        var progress = Math.Clamp((now - _transitionStarted).TotalSeconds / _transitionSeconds, 0, 1);
        var eased = EasingFunctions.Evaluate(_rule.EasingCurve, progress);
        var value = _transitionFrom + (_transitionTarget - _transitionFrom) * eased;
        _currentPercent = (float)Math.Clamp(value, 0, 100);
        if (progress < 1) return;
        _currentPercent = _transitionTarget;
        _transitioning = false;
    }

    private FanDecision Hold() => new(_phase, true, _heldPercent);

    private FanDecision Rest()
    {
        _currentPercent = _rule.BaselinePercent;
        _transitioning = false;
        return _rule.BaselinePercent > 0
            ? new FanDecision(_phase, true, _currentPercent)
            : new FanDecision(_phase, false, 0);
    }
}

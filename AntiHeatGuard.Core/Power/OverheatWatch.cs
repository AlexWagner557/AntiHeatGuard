namespace SysTempControl;

/// <summary>Один запрос на эпизод непрерывного нагрева. Отмена в Windows не вызывает повтор.</summary>
internal sealed class OverheatWatch
{
    private const long MaxSampleGapMs = 6_000;
    private bool _enabled;
    private float _threshold;
    private TimeSpan _duration;
    private long? _sinceMs;
    private long _lastSampleMs;
    private bool _issued;

    internal void Configure(PowerSettings settings)
    {
        var duration = TimeSpan.FromSeconds(Math.Clamp(settings.OverheatSeconds, 60, 3600));
        if (_enabled == settings.OverheatProtection && _threshold == settings.OverheatTemp
            && _duration == duration) return;

        _enabled = settings.OverheatProtection;
        _threshold = settings.OverheatTemp;
        _duration = duration;
        _sinceMs = null;
        _issued = false;
    }

    internal bool Observe(ReadOnlySpan<float?> temperatures, long nowMs)
    {
        if (!_enabled) return false;
        var measured = false;
        var hot = false;
        foreach (var sample in temperatures)
        {
            if (sample is not { } value || !float.IsFinite(value)) continue;
            measured = true;
            if (value < _threshold) continue;
            hot = true;
            break;
        }

        if (!measured || nowMs - _lastSampleMs > MaxSampleGapMs) _sinceMs = null;
        _lastSampleMs = nowMs;
        if (!measured) return false;
        if (!hot) _issued = false;
        if (_issued || !Update(nowMs, hot, _duration)) return false;
        _issued = true;
        return true;
    }

    internal bool Update(DateTime now, bool hot, TimeSpan duration) =>
        Update(now.Ticks / TimeSpan.TicksPerMillisecond, hot, duration);

    private bool Update(long nowMs, bool hot, TimeSpan duration)
    {
        if (!hot)
        {
            _sinceMs = null;
            return false;
        }
        _sinceMs ??= nowMs;
        return nowMs - _sinceMs.Value >= duration.TotalMilliseconds;
    }
}

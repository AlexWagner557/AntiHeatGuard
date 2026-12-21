namespace SysTempControl;

/// <summary>Оценивает каждый замер на потоке датчиков, независимо от видимости строк и профиля.</summary>
internal sealed class EmergencyCooling(IReadOnlyList<SensorReading> sensors, Action<string>? log)
{
    private const float CpuThreshold = 95;
    private const float OtherThreshold = 101;
    private const float RecoveryThreshold = 95;
    private const long RecoveryMs = 30_000;
    private const long MaxSampleGapMs = 6_000; // Три обычных интервала опроса.
    private readonly bool[] _mustRecover = new bool[sensors.Count];
    private volatile bool _active;
    private long? _coolSince;
    private long _lastSample;

    internal bool IsActive => _active;
    internal event Action? Changed;

    // Проверяем CPU и GPU до потенциально медленного запроса температур дисков.
    internal void CheckForHeat(ReadOnlySpan<float?> values, int offset = 0)
    {
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i] is not { } value || !float.IsFinite(value)) continue;
            var sensor = sensors[offset + i];
            var threshold = sensor.Group == SensorGroup.Cpu ? CpuThreshold : OtherThreshold;
            if (value < threshold) continue;
            _mustRecover[offset + i] = true;
            _coolSince = null;
            if (_active) continue;
            _active = true;
            Changed?.Invoke();
            log?.Invoke($"Аварийное охлаждение: {sensor.DisplayName} {value:F1} °C, запрос 100% для всех вентиляторов.");
        }
    }

    // Только завершённые измерения подтверждают остывание. Время сна не засчитываем.
    internal void CheckRecovery(ReadOnlySpan<float?> values, long nowMs)
    {
        if (!_active) return;
        var cool = true;
        for (var i = 0; i < sensors.Count; i++)
        {
            if (values[i] is { } value && float.IsFinite(value))
            {
                if (value >= RecoveryThreshold) _mustRecover[i] = true;
                else continue;
            }
            if (_mustRecover[i]) cool = false;
        }

        if (!cool || nowMs - _lastSample > MaxSampleGapMs) _coolSince = null;
        _lastSample = nowMs;
        if (!cool) return;
        _coolSince ??= nowMs;
        if (nowMs - _coolSince.Value < RecoveryMs) return;

        Array.Clear(_mustRecover);
        _coolSince = null;
        _active = false;
        Changed?.Invoke();
        log?.Invoke("Аварийное охлаждение завершено: 30 с ниже 95 °C, возврат к текущему профилю.");
    }
}

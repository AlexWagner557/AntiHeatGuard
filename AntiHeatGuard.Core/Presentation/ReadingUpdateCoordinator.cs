namespace SysTempControl;

/// <summary>
/// Переносит снимки worker-опроса на UI-поток и объединяет частые события.
/// Методы, кроме Schedule, вызываются на UI-потоке.
/// </summary>
internal sealed class ReadingUpdateCoordinator : IDisposable
{
    private readonly IReadingSnapshotSource _sensors;
    private readonly IReadingSnapshotSource _fans;
    private readonly Action<Action> _enqueue;
    private readonly UiStallMonitor? _uiDiagnostics;
    private int _pending;
    private bool _started;

    internal ReadingUpdateCoordinator(IReadingSnapshotSource sensors, IReadingSnapshotSource fans,
        Action<Action> enqueue, UiStallMonitor? uiDiagnostics = null)
    {
        _sensors = sensors;
        _fans = fans;
        _enqueue = enqueue;
        _uiDiagnostics = uiDiagnostics;
    }

    internal event Action? ReadingsApplied;

    internal void Start()
    {
        if (_started) return;
        _sensors.Changed += Schedule;
        _fans.Changed += Schedule;
        _started = true;
    }

    internal void Schedule()
    {
        if (Interlocked.Exchange(ref _pending, 1) != 0) return;
        _enqueue(ApplyPending);
    }

    private void ApplyPending()
    {
        Volatile.Write(ref _pending, 0);
        bool changed;
        using (_uiDiagnostics?.Measure("Sensors.ApplyLatest")) changed = _sensors.ApplyLatest();
        using (_uiDiagnostics?.Measure("Fans.ApplyLatest")) changed |= _fans.ApplyLatest();
        if (changed) ReadingsApplied?.Invoke();
    }

    public void Dispose()
    {
        if (!_started) return;
        _sensors.Changed -= Schedule;
        _fans.Changed -= Schedule;
        _started = false;
    }
}

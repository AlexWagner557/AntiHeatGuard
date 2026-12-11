using System.Diagnostics;

namespace SysTempControl;

/// <summary>
/// Необязательная диагностика UI: периодический probe и именованные замеры.
/// Таймер существует только при включённом логировании.
/// </summary>
internal sealed class UiStallMonitor : IDisposable
{
    private static readonly IDisposable EmptyScope = new EmptyDisposable();

    private readonly Action<Action> _enqueue;
    private readonly IDiagnosticLog _log;
    private readonly TimeSpan _probeInterval;
    private readonly TimeSpan _stallThreshold;
    private readonly TimeSpan _operationThreshold;
    private readonly Func<long> _getTimestamp;
    private readonly Func<long, long, TimeSpan> _elapsed;
    private readonly bool _useTimer;
    private readonly object _gate = new();
    private Timer? _timer;
    private bool _enabled;
    private bool _disposed;
    private string? _currentOperation;
    private long _currentOperationStarted;
    private string? _lastOperation;
    private TimeSpan _lastOperationDuration;
    private long _lastHeartbeat;
    private int _probePending;
    private int _generation;

    internal UiStallMonitor(Action<Action> enqueue, IDiagnosticLog log,
        TimeSpan? probeInterval = null, TimeSpan? stallThreshold = null,
        TimeSpan? operationThreshold = null, bool useTimer = true,
        Func<long>? getTimestamp = null, Func<long, long, TimeSpan>? elapsed = null)
    {
        _enqueue = enqueue;
        _log = log;
        _probeInterval = probeInterval ?? TimeSpan.FromMilliseconds(500);
        _stallThreshold = stallThreshold ?? TimeSpan.FromMilliseconds(750);
        _operationThreshold = operationThreshold ?? TimeSpan.FromMilliseconds(250);
        _useTimer = useTimer;
        _getTimestamp = getTimestamp ?? Stopwatch.GetTimestamp;
        _elapsed = elapsed ?? Stopwatch.GetElapsedTime;
    }

    internal void SetEnabled(bool enabled)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_enabled == enabled) return;
            _enabled = enabled;
            _generation++;
            if (enabled)
            {
                _lastHeartbeat = _getTimestamp();
                if (_useTimer)
                    _timer = new Timer(_ => Probe(), null, _probeInterval, _probeInterval);
            }
            else
            {
                _timer?.Dispose();
                _timer = null;
                _currentOperation = null;
                _lastOperation = null;
                Interlocked.Exchange(ref _probePending, 0);
            }
        }
    }

    internal IDisposable Measure(string operation, TimeSpan? threshold = null)
    {
        lock (_gate)
        {
            if (!_enabled || _disposed) return EmptyScope;
            var started = _getTimestamp();
            var scope = new OperationScope(this, operation, started,
                _currentOperation, _currentOperationStarted, _generation, threshold);
            _currentOperation = operation;
            _currentOperationStarted = started;
            return scope;
        }
    }

    // Вызывается timer-ом в приложении и напрямую в тестах без реального времени.
    internal void Probe()
    {
        int generation;
        lock (_gate)
        {
            if (!_enabled || _disposed) return;
            generation = _generation;
        }
        if (Interlocked.Exchange(ref _probePending, 1) != 0) return;

        var queuedAt = _getTimestamp();
        try { _enqueue(() => Heartbeat(queuedAt, generation)); }
        catch
        {
            Interlocked.Exchange(ref _probePending, 0);
            // Диагностика не должна становиться причиной падения приложения.
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _enabled = false;
            _generation++;
            _timer?.Dispose();
            _timer = null;
            _currentOperation = null;
        }
        Interlocked.Exchange(ref _probePending, 0);
    }

    private void Heartbeat(long queuedAt, int generation)
    {
        Interlocked.Exchange(ref _probePending, 0);
        TimeSpan queueDelay;
        TimeSpan heartbeatGap;
        string? current;
        TimeSpan currentDuration;
        string? last;
        TimeSpan lastDuration;
        lock (_gate)
        {
            if (!_enabled || _disposed || generation != _generation) return;
            var now = _getTimestamp();
            queueDelay = _elapsed(queuedAt, now);
            heartbeatGap = _elapsed(_lastHeartbeat, now);
            _lastHeartbeat = now;
            current = _currentOperation;
            currentDuration = current is null ? TimeSpan.Zero : _elapsed(_currentOperationStarted, now);
            last = _lastOperation;
            lastDuration = _lastOperationDuration;
        }

        if (queueDelay < _stallThreshold && heartbeatGap < _stallThreshold + _probeInterval) return;
        _log.Write($"Диагностика UI: задержка очереди {queueDelay.TotalMilliseconds:F0} мс, " +
            $"между откликами {heartbeatGap.TotalMilliseconds:F0} мс; " +
            $"текущая операция: {current ?? "нет"} ({currentDuration.TotalMilliseconds:F0} мс); " +
            $"последняя: {last ?? "нет"} " +
            $"({lastDuration.TotalMilliseconds:F0} мс)");
    }

    private void EndOperation(OperationScope scope)
    {
        TimeSpan duration;
        lock (_gate)
        {
            if (_disposed || scope.Generation != _generation) return;
            duration = _elapsed(scope.Started, _getTimestamp());
            if (_currentOperation == scope.Name)
            {
                _currentOperation = scope.PreviousOperation;
                _currentOperationStarted = scope.PreviousStarted;
            }
            _lastOperation = scope.Name;
            _lastOperationDuration = duration;
        }

        if (duration >= (scope.Threshold ?? _operationThreshold))
            _log.Write($"Диагностика UI: операция {scope.Name} заняла {duration.TotalMilliseconds:F0} мс");
    }

    private sealed class OperationScope(UiStallMonitor owner, string name, long started,
        string? previousOperation, long previousStarted, int generation,
        TimeSpan? threshold) : IDisposable
    {
        private UiStallMonitor? _owner = owner;
        internal string Name { get; } = name;
        internal long Started { get; } = started;
        internal string? PreviousOperation { get; } = previousOperation;
        internal long PreviousStarted { get; } = previousStarted;
        internal int Generation { get; } = generation;
        internal TimeSpan? Threshold { get; } = threshold;

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.EndOperation(this);
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public void Dispose() { }
    }
}

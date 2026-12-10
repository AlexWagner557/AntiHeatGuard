namespace SysTempControl;

internal sealed class SensorPollLoop(Action update, Action release, Action<string>? log)
{
    private readonly object _gate = new();
    private CancellationTokenSource? _cancellation;
    private Task? _loop;
    private Task? _stopping;

    internal void Start(int intervalMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMs);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_stopping is not null, this);
            if (_loop is not null)
                throw new InvalidOperationException("Опрос уже запущен.");

            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;
            _loop = Task.Run(() => PollAsync(intervalMs, token));
        }
    }

    internal Task StopAsync()
    {
        lock (_gate)
        {
            if (_stopping is not null) return _stopping;

            _cancellation?.Cancel();
            return _stopping = Task.Run(StopAndReleaseAsync);
        }
    }

    private async Task PollAsync(int intervalMs, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try { update(); }
                catch (Exception error)
                {
                    log?.Invoke($"Ошибка опроса: {error.GetType().Name}: {error.Message}");
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private async Task StopAndReleaseAsync()
    {
        try
        {
            if (_loop is not null)
                await _loop.ConfigureAwait(false);
        }
        finally
        {
            try { release(); }
            finally { _cancellation?.Dispose(); }
        }
    }
}

namespace SysTempControl;

/// <summary>Один общий асинхронный выход: сначала отключение UI, затем ожидание сервисов.</summary>
internal sealed class AppShutdownCoordinator(
    Action detachUi,
    List<(string Name, Func<Task> StopAsync)> steps,
    TimeSpan stepTimeout,
    Action<string>? log = null)
{
    private readonly object _gate = new();
    private Task? _running;

    internal Task RunAsync()
    {
        lock (_gate) return _running ??= RunCoreAsync();
    }

    private async Task RunCoreAsync()
    {
        try { detachUi(); }
        catch (Exception error) { log?.Invoke($"Отключение UI при выходе: {error.Message}"); }

        foreach (var step in steps)
        {
            try
            {
                await step.StopAsync().WaitAsync(stepTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                log?.Invoke($"Выход: шаг «{step.Name}» превысил {stepTimeout.TotalSeconds:F0} с");
            }
            catch (Exception error)
            {
                log?.Invoke($"Выход: шаг «{step.Name}»: {error.Message}");
            }
        }
    }
}

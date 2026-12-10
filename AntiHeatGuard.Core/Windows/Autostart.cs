using System.Diagnostics;

namespace SysTempControl;

/// <summary>Доступ к задаче Планировщика, запускающей Anti Heat Guard при входе.</summary>
internal static class Autostart
{
    private const string TaskName = "AntiHeatGuard";
    private const string LegacyTaskName = "SysTempControl";
    private static readonly SemaphoreSlim CommandGate = new(1);

    internal static async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["/query", "/tn", TaskName], cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    internal static async Task<string?> SetAsync(bool enable, CancellationToken cancellationToken = default)
    {
        // Убираем задачу времён SysTempControl, чтобы не было дублей автозапуска.
        _ = await RunAsync(["/delete", "/tn", LegacyTaskName, "/f"], cancellationToken)
            .ConfigureAwait(false);
        // Environment.ProcessPath — без привязки к WinForms (ядро используется и WinUI-хостом).
        var executablePath = Environment.ProcessPath ?? "";
        var result = await RunAsync(ChangeArguments(enable, executablePath), cancellationToken)
            .ConfigureAwait(false);
        return result.ExitCode == 0 ? null
            : string.IsNullOrWhiteSpace(result.Output) ? $"schtasks: код {result.ExitCode}" : result.Output;
    }

    /// <summary>Удаляет задачу времён SysTempControl; true, если такая задача была.</summary>
    internal static async Task<bool> RemoveLegacyAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(["/delete", "/tn", LegacyTaskName, "/f"], cancellationToken)
            .ConfigureAwait(false);
        return result.ExitCode == 0;
    }

    internal static async Task WaitForIdleAsync()
    {
        await CommandGate.WaitAsync().ConfigureAwait(false);
        CommandGate.Release();
    }

    internal static string[] ChangeArguments(bool enable, string executablePath) => enable
        ? ["/create", "/tn", TaskName, "/tr", $"\"{executablePath}\"", "/sc", "onlogon", "/rl", "highest", "/f"]
        : ["/delete", "/tn", TaskName, "/f"];

    private static async Task<ProcessResult> RunAsync(string[] arguments, CancellationToken cancellationToken)
    {
        await CommandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"));
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);
            return await Task.Run(() => SchedulerProcess.RunAsync(
                startInfo, TimeSpan.FromSeconds(10), cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            CommandGate.Release();
        }
    }
}

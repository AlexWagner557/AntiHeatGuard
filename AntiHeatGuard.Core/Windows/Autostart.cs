namespace SysTempControl;

/// <summary>Доступ к задаче Планировщика, запускающей Anti Heat Guard при входе.</summary>
internal static class Autostart
{
    internal const string TaskName = @"AntiHeatGuard\AHG-Autostart";
    private const string LegacyTaskName = "SysTempControl";
    private const string LegacyRootTaskName = "AntiHeatGuard";

    internal static readonly string[] TaskNames = [TaskName, LegacyTaskName, LegacyRootTaskName];

    internal static async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        foreach (var name in TaskNames)
        {
            var result = await ScheduledTaskRunner.RunAsync(["/query", "/tn", name], cancellationToken)
                .ConfigureAwait(false);
            if (result.ExitCode == 0) return true;
            if (!ScheduleService.IsMissing(result.Output)) throw new IOException(result.Output);
        }
        return false;
    }

    internal static async Task<string?> SetAsync(bool enable, CancellationToken cancellationToken = default)
    {
        await RemoveLegacyAsync(cancellationToken).ConfigureAwait(false);
        var executablePath = Environment.ProcessPath ?? "";
        var result = enable
            ? await ScheduledTaskRunner.CreateFromXmlAsync(TaskName,
                ScheduledTaskDefinition.Logon(TaskName, executablePath), cancellationToken).ConfigureAwait(false)
            : await ScheduledTaskRunner.RunAsync(["/delete", "/tn", TaskName, "/f"], cancellationToken)
                .ConfigureAwait(false);
        return result.ExitCode == 0 || !enable && ScheduleService.IsMissing(result.Output) ? null
            : string.IsNullOrWhiteSpace(result.Output) ? $"schtasks: код {result.ExitCode}" : result.Output;
    }

    /// <summary>Удаляет задачи прежних версий; true, если старая задача была удалена.</summary>
    internal static async Task<bool> RemoveLegacyAsync(CancellationToken cancellationToken = default)
    {
        var legacy = await ScheduledTaskRunner.RunAsync(["/delete", "/tn", LegacyTaskName, "/f"], cancellationToken)
            .ConfigureAwait(false);
        var root = await ScheduledTaskRunner.RunAsync(["/delete", "/tn", LegacyRootTaskName, "/f"], cancellationToken)
            .ConfigureAwait(false);
        return legacy.ExitCode == 0 || root.ExitCode == 0;
    }

    internal static Task WaitForIdleAsync() => ScheduledTaskRunner.WaitForIdleAsync();
}

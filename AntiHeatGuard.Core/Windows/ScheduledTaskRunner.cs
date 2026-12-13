using System.Diagnostics;

namespace SysTempControl;

/// <summary>Единая неблокирующая точка вызовов schtasks для автозапуска и расписаний.</summary>
internal static class ScheduledTaskRunner
{
    private static readonly SemaphoreSlim CommandGate = new(1);

    internal static async Task<ProcessResult> RunAsync(IEnumerable<string> arguments,
        CancellationToken cancellationToken = default)
    {
        await CommandGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"));
            foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);
            return await Task.Run(() => SchedulerProcess.RunAsync(
                startInfo, TimeSpan.FromSeconds(10), cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            CommandGate.Release();
        }
    }

    internal static async Task<ProcessResult> CreateFromXmlAsync(string taskName, string xml,
        CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ahg-task-{Guid.NewGuid():N}.xml");
        try
        {
            await File.WriteAllTextAsync(path, xml, new System.Text.UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            return await RunAsync(["/create", "/tn", taskName, "/xml", path, "/f"], cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            try { File.Delete(path); } catch { /* временный файл не влияет на задание */ }
        }
    }

    internal static async Task<ProcessResult> QueryFolderAsync(CancellationToken cancellationToken = default) =>
        await RunAsync(["/query", "/tn", @"\AntiHeatGuard", "/fo", "CSV", "/nh"], cancellationToken)
            .ConfigureAwait(false);

    internal static async Task WaitForIdleAsync()
    {
        await CommandGate.WaitAsync().ConfigureAwait(false);
        CommandGate.Release();
    }
}

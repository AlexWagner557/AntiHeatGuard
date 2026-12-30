using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace SysTempControl;

internal readonly record struct ProcessResult(int ExitCode, string Output);

internal static class SchedulerProcess
{
    internal static async Task<ProcessResult> RunAsync(
        ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        startInfo.UseShellExecute = false;
        startInfo.CreateNoWindow = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        // schtasks и cmd на русской Windows выводят OEM, а не UTF-8/ANSI.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var consoleEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        startInfo.StandardOutputEncoding = consoleEncoding;
        startInfo.StandardErrorEncoding = consoleEncoding;
        try
        {
            deadline.Token.ThrowIfCancellationRequested();
            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Процесс не запущен.");
            using var output = process.StandardOutput;
            using var errors = process.StandardError;
            try
            {
                var stdout = output.ReadToEndAsync(deadline.Token);
                var stderr = errors.ReadToEndAsync(deadline.Token);
                var exit = process.WaitForExitAsync(deadline.Token);
                await Task.WhenAll(stdout, stderr, exit).WaitAsync(deadline.Token).ConfigureAwait(false);
                return new(process.ExitCode, ((await stdout) + (await stderr)).Trim());
            }
            catch (OperationCanceledException)
            {
                await TerminateAsync(process).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                return new(-1, "Истекло время ожидания команды Планировщика.");
            }
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            return new(-1, error.Message);
        }
    }

    private static async Task TerminateAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await process.WaitForExitAsync(cleanup.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or OperationCanceledException)
        {
            Trace.TraceWarning("Не удалось подтвердить остановку процесса: {0}", error.Message);
        }
    }
}

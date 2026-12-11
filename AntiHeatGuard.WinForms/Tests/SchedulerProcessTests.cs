using System.Diagnostics;

namespace SysTempControl.Tests;

public sealed class SchedulerProcessTests
{
    [Fact]
    public async Task BothOutputStreamsAreDrained()
    {
        var process = PowerShell("[Console]::Error.Write(('e' * 131072)); [Console]::Out.Write(('o' * 131072))");
        var result = await SchedulerProcess.RunAsync(process, TimeSpan.FromSeconds(15));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(262144, result.Output.Length);
        Assert.StartsWith("oooo", result.Output);
        Assert.EndsWith("eeee", result.Output);
    }

    [Fact]
    public async Task TimeoutCoversUnfinishedOutput()
    {
        var started = Stopwatch.StartNew();
        var process = PowerShell("Start-Sleep -Seconds 30");
        var result = await SchedulerProcess.RunAsync(process, TimeSpan.FromMilliseconds(350));

        Assert.Equal(-1, result.ExitCode);
        Assert.Contains("Истекло", result.Output);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void ExecutablePathStaysOneQuotedTaskArgument()
    {
        var path = @"C:\Program Files\Температура\AntiHeatGuard.exe";
        var arguments = Autostart.ChangeArguments(true, path);

        Assert.Equal("/tr", arguments[3]);
        Assert.Equal("\"" + path + "\"", arguments[4]);
        Assert.Contains("highest", arguments);
        Assert.Equal(["/delete", "/tn", "AntiHeatGuard", "/f"], Autostart.ChangeArguments(false, path));
    }

    private static ProcessStartInfo PowerShell(string command)
    {
        var process = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,
            "WindowsPowerShell", "v1.0", "powershell.exe"));
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", command })
            process.ArgumentList.Add(argument);
        return process;
    }
}

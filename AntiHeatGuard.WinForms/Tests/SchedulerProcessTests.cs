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
    public async Task RussianOemOutputIsDecodedCorrectly()
    {
        var process = PowerShell("[Console]::Out.Write('ОШИБКА: задание не найдено')");
        var result = await SchedulerProcess.RunAsync(process, TimeSpan.FromSeconds(15));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("ОШИБКА: задание не найдено", result.Output);
    }

    [Fact]
    public void AutostartXmlContainsAhgMetadataAndInteractiveLogon()
    {
        var path = @"C:\Program Files\Температура\AntiHeatGuard.exe";
        var xml = ScheduledTaskDefinition.Logon(Autostart.TaskName, path);

        Assert.Contains("AHG", xml);
        Assert.Contains(AppContext.BaseDirectory, xml);
        Assert.Contains(path, xml);
        Assert.Contains("HighestAvailable", xml);
        Assert.Contains("InteractiveToken", xml);
        Assert.Contains("PT15S", xml);
        Assert.Contains("encoding=\"UTF-16\"", xml);
        Assert.Contains(Autostart.TaskName, xml);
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

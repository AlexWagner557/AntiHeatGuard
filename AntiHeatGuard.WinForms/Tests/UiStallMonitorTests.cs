namespace SysTempControl.Tests;

public sealed class UiStallMonitorTests
{
    [Fact]
    public void DisabledMonitorDoesNotProbeOrMeasure()
    {
        using var harness = new Harness();
        harness.Monitor.SetEnabled(false);

        harness.Monitor.Probe();
        using (harness.Monitor.Measure("Widget.ResizeToContent")) harness.Now = 2000;

        Assert.Empty(harness.Queue);
        Assert.Empty(harness.Log.Lines);
    }

    [Fact]
    public void LongOperationLogsNameAndDuration()
    {
        using var harness = new Harness();
        var scope = harness.Monitor.Measure("Widget.ResizeToContent");

        harness.Now = 300;
        scope.Dispose();

        var line = Assert.Single(harness.Log.Lines);
        Assert.Contains("Widget.ResizeToContent", line);
        Assert.Contains("300", line);
    }

    [Fact]
    public void DetailedOperationUsesItsOwnThreshold()
    {
        using var harness = new Harness();
        var scope = harness.Monitor.Measure("TrayFallback.SetIcon", TimeSpan.FromMilliseconds(25));

        harness.Now = 30;
        scope.Dispose();

        var line = Assert.Single(harness.Log.Lines);
        Assert.Contains("TrayFallback.SetIcon", line);
        Assert.Contains("30", line);
    }

    [Fact]
    public void DelayedHeartbeatReportsCurrentOperation()
    {
        using var harness = new Harness();
        using var scope = harness.Monitor.Measure("TrayIcon.ForceCreate");
        harness.Now = 10;
        harness.Monitor.Probe();

        harness.Now = 900;
        Assert.Single(harness.Queue).Invoke();

        Assert.Contains(harness.Log.Lines, line =>
            line.Contains("задержка очереди") && line.Contains("TrayIcon.ForceCreate"));
    }

    [Fact]
    public void ProbesCoalesceAndOldGenerationCannotLogAfterReenable()
    {
        using var harness = new Harness();
        harness.Now = 10;
        harness.Monitor.Probe();
        harness.Monitor.Probe();
        Assert.Single(harness.Queue);

        harness.Monitor.SetEnabled(false);
        harness.Monitor.SetEnabled(true);
        harness.Now = 2000;
        harness.Queue.Dequeue().Invoke();

        Assert.Empty(harness.Log.Lines);
    }

    private sealed class Harness : IDisposable
    {
        internal Harness()
        {
            Monitor = new UiStallMonitor(Queue.Enqueue, Log,
                TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(750),
                TimeSpan.FromMilliseconds(250), useTimer: false,
                () => Now, (started, ended) => TimeSpan.FromMilliseconds(ended - started));
            Monitor.SetEnabled(true);
        }

        internal long Now { get; set; }
        internal Queue<Action> Queue { get; } = new();
        internal FakeLog Log { get; } = new();
        internal UiStallMonitor Monitor { get; }
        public void Dispose() => Monitor.Dispose();
    }

    private sealed class FakeLog : IDiagnosticLog
    {
        internal List<string> Lines { get; } = [];
        public void SetEnabled(bool enabled) { }
        public void Write(string line) => Lines.Add(line);
        public Task StopAsync() => Task.CompletedTask;
    }
}

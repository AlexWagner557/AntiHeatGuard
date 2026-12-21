namespace SysTempControl.Tests;

public sealed class GroupProfileMonitorTests
{
    private static ProfileGroup Group(string name, string profile, params string[] programs) => new()
    {
        Name = name,
        ProfileName = profile,
        Programs = [.. programs]
    };

    private static HashSet<string> Processes(params string[] names) =>
        new(names, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void FirstMatchingGroupWins()
    {
        var groups = new List<ProfileGroup>
        {
            Group("Игры", "Агрессивный", "game.exe"),
            Group("Рендер", "Оптимальный", "game.exe", "blender.exe")
        };

        Assert.Equal("Агрессивный", GroupProfileMonitor.Match(groups, Processes("game")));
    }

    [Fact]
    public void SkipsGroupsWithoutProfileOrPrograms()
    {
        var groups = new List<ProfileGroup>
        {
            Group("Без профиля", "", "game.exe"),
            Group("Без программ", "Оптимальный"),
            Group("Рабочая", "Умеренный", "code.exe")
        };

        Assert.Equal("Умеренный", GroupProfileMonitor.Match(groups, Processes("game", "code")));
    }

    [Fact]
    public void ReturnsNullWhenNothingRuns()
    {
        var groups = new List<ProfileGroup> { Group("Игры", "Агрессивный", "game.exe") };

        Assert.Null(GroupProfileMonitor.Match(groups, Processes("notepad")));
        Assert.Null(GroupProfileMonitor.Match([], Processes("game")));
    }

    [Theory]
    [InlineData("game.exe")]
    [InlineData("GAME.EXE")]
    [InlineData("game")]
    [InlineData(@"C:\Games\game.exe")]
    public void ProgramMatchesByProcessName(string entry)
    {
        Assert.True(GroupProfileMonitor.ProgramMatches(entry, Processes("Game")));
        Assert.False(GroupProfileMonitor.ProgramMatches(entry, Processes("other")));
    }

    [Fact]
    public void EmptyEntryDoesNotMatch()
    {
        Assert.False(GroupProfileMonitor.ProgramMatches("  ", Processes("game")));
    }
}


public sealed class GroupProfileMonitorLifecycleTests
{
    [Fact]
    public async Task EvaluationsDoNotOverlapAndStopWaitsForCurrentScan()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var unblock = new ManualResetEventSlim();
        var active = 0;
        var maximumActive = 0;
        var scans = 0;

        ISet<string> Scan()
        {
            var current = Interlocked.Increment(ref active);
            InterlockedExtensions.Max(ref maximumActive, current);
            if (Interlocked.Increment(ref scans) == 1)
            {
                entered.TrySetResult();
                if (!unblock.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            }
            Interlocked.Decrement(ref active);
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "game" };
        }

        using var monitor = new GroupProfileMonitor(_ => { }, Scan);
        var groups = new[]
        {
            new ProfileGroup { Name = "Игры", ProfileName = "Агрессивный", Programs = ["game"] }
        };
        monitor.Configure(groups);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        monitor.Configure(groups);

        var stop = monitor.StopAsync();
        Assert.Same(stop, monitor.StopAsync());
        Assert.False(stop.IsCompleted);

        unblock.Set();
        await stop.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, maximumActive);
        Assert.Equal(2, scans);
        Assert.Equal("Агрессивный", monitor.CurrentMatch);
    }

    [Fact]
    public async Task EditingGroupsDuringScanDoesNotChangePublishedConfiguration()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var unblock = new ManualResetEventSlim();
        using var monitor = new GroupProfileMonitor(_ => { }, () =>
        {
            entered.TrySetResult();
            if (!unblock.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return new HashSet<string> { "game" };
        });
        var group = new ProfileGroup { ProfileName = "Агрессивный", Programs = ["game"] };
        monitor.Configure([group]);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        group.Programs.Clear();
        unblock.Set();
        await monitor.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Агрессивный", monitor.CurrentMatch);
    }

    private static class InterlockedExtensions
    {
        internal static void Max(ref int location, int value)
        {
            int current;
            while ((current = Volatile.Read(ref location)) < value
                && Interlocked.CompareExchange(ref location, value, current) != current) { }
        }
    }
}

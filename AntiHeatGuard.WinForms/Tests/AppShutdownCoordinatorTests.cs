namespace SysTempControl.Tests;

public sealed class AppShutdownCoordinatorTests
{
    [Fact]
    public async Task ConcurrentRunsShareOneSequentialShutdown()
    {
        var detachCount = 0;
        var stopCount = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var coordinator = new AppShutdownCoordinator(
            () => Interlocked.Increment(ref detachCount),
            [("service", async () =>
            {
                Interlocked.Increment(ref stopCount);
                await release.Task;
            })],
            TimeSpan.FromSeconds(5));

        var first = coordinator.RunAsync();
        var second = coordinator.RunAsync();

        Assert.Same(first, second);
        Assert.Equal(1, detachCount);
        Assert.Equal(1, stopCount);
        Assert.False(first.IsCompleted);

        release.SetResult();
        await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, detachCount);
        Assert.Equal(1, stopCount);
    }

    [Fact]
    public async Task TimeoutIsObservedAsynchronouslyAndNextStepRuns()
    {
        var nextCalled = false;
        var errors = new List<string>();
        var never = new TaskCompletionSource();
        var coordinator = new AppShutdownCoordinator(() => { },
        [
            ("slow", () => never.Task),
            ("next", () =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            })
        ], TimeSpan.FromMilliseconds(20), errors.Add);

        await coordinator.RunAsync().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(nextCalled);
        Assert.Contains(errors, message => message.Contains("slow", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DetachAndStepFailuresDoNotPreventRemainingSteps()
    {
        var nextCalled = false;
        var errors = new List<string>();
        var coordinator = new AppShutdownCoordinator(
            () => throw new InvalidOperationException("detach"),
            [
                ("broken", () => throw new InvalidOperationException("stop")),
                ("next", () =>
                {
                    nextCalled = true;
                    return Task.CompletedTask;
                })
            ], TimeSpan.FromSeconds(1), errors.Add);

        await coordinator.RunAsync().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(nextCalled);
        Assert.Equal(2, errors.Count);
    }
}

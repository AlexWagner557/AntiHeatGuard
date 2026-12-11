namespace SysTempControl.Tests;

public sealed class SensorPollingTests
{
    [Fact]
    public async Task StopWaitsForCurrentReadAndReleasesOnlyOnce()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var unblock = new ManualResetEventSlim();
        var released = 0;
        var loop = new SensorPollLoop(() =>
        {
            entered.TrySetResult();
            if (!unblock.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException();
        }, () => Interlocked.Increment(ref released), null);
        loop.Start(10);

        Task stop;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            stop = loop.StopAsync();
            Assert.Same(stop, loop.StopAsync());
            Assert.False(stop.IsCompleted);
            Assert.Equal(0, Volatile.Read(ref released));
        }
        finally
        {
            unblock.Set();
            await loop.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }

        Assert.Equal(1, released);
        Assert.Throws<ObjectDisposedException>(() => loop.Start(10));
    }

    [Fact]
    public async Task CancellationBeforeFirstTickSkipsHardware()
    {
        var updates = 0;
        var loop = new SensorPollLoop(() => Interlocked.Increment(ref updates), () => { }, null);
        loop.Start(60_000);

        try { Assert.Throws<InvalidOperationException>(() => loop.Start(60_000)); }
        finally { await loop.StopAsync().WaitAsync(TimeSpan.FromSeconds(5)); }

        Assert.Equal(0, updates);
    }

    [Fact]
    public async Task PollingContinuesAfterReadError()
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var updates = 0;
        var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var loop = new SensorPollLoop(() =>
        {
            if (Interlocked.Increment(ref updates) == 1)
                throw new InvalidOperationException("synthetic read");
            completed.TrySetResult();
        }, () => { }, errors.Enqueue);

        loop.Start(10);
        try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
        finally { await loop.StopAsync().WaitAsync(TimeSpan.FromSeconds(5)); }

        Assert.Contains("synthetic read", Assert.Single(errors));
    }

    [Fact]
    public void IdenticalSamplesAllocateNothingAndRequestNoRedraw()
    {
        var snapshots = new TemperatureSnapshots(2);
        SensorReading[] readings = [SettingsTests.Reading("cpu"), SettingsTests.Reading("gpu")];
        snapshots.SamplingBuffer[0] = 52.5f;
        snapshots.SamplingBuffer[1] = 71;
        snapshots.Publish();
        Assert.True(snapshots.ApplyTo(readings));

        var notifications = 0;
        var redraws = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 10_000; index++)
        {
            if (snapshots.Publish())
                notifications++;
            if (snapshots.ApplyTo(readings))
                redraws++;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, notifications);
        Assert.Equal(0, redraws);
        Assert.Equal(0, allocated);
        Assert.Equal(52.5f, readings[0].Temperature);
        Assert.Equal(71f, readings[1].Temperature);
    }

    [Fact]
    public async Task ReaderSeesOneCompleteBatchDuringConcurrentPublication()
    {
        var snapshots = new TemperatureSnapshots(2);
        SensorReading[] readings = [SettingsTests.Reading("cpu"), SettingsTests.Reading("gpu")];
        var worker = Task.Run(() =>
        {
            for (var generation = 0; generation < 10_000; generation++)
            {
                snapshots.SamplingBuffer[0] = generation;
                snapshots.SamplingBuffer[1] = generation;
                snapshots.Publish();
            }
        });

        for (var index = 0; index < 10_000; index++)
        {
            snapshots.ApplyTo(readings);
            Assert.Equal(readings[0].Temperature, readings[1].Temperature);
        }

        await worker;
        snapshots.ApplyTo(readings);
        Assert.Equal(9_999f, readings[1].Temperature);
    }
}

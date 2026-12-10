namespace SysTempControl.Tests;

public sealed class ReadingUpdateCoordinatorTests
{
    [Fact]
    public void CoalescesWorkerSignalsIntoOneUiUpdate()
    {
        var sensors = new FakeSource();
        var fans = new FakeSource();
        var queue = new Queue<Action>();
        using var coordinator = new ReadingUpdateCoordinator(sensors, fans, queue.Enqueue);
        var notifications = 0;
        coordinator.ReadingsApplied += () => notifications++;
        coordinator.Start();
        sensors.HasChanges = fans.HasChanges = true;

        sensors.Raise();
        fans.Raise();
        sensors.Raise();

        Assert.Single(queue);
        queue.Dequeue()();
        Assert.Equal(1, sensors.ApplyCount);
        Assert.Equal(1, fans.ApplyCount);
        Assert.Equal(1, notifications);
        Assert.Empty(queue);
    }

    [Fact]
    public void UnchangedSnapshotDoesNotRedrawAndDisposeUnsubscribes()
    {
        var sensors = new FakeSource();
        var fans = new FakeSource();
        var queue = new Queue<Action>();
        var coordinator = new ReadingUpdateCoordinator(sensors, fans, queue.Enqueue);
        var notifications = 0;
        coordinator.ReadingsApplied += () => notifications++;
        coordinator.Start();

        sensors.Raise();
        queue.Dequeue()();
        Assert.Equal(0, notifications);

        coordinator.Dispose();
        sensors.Raise();
        fans.Raise();
        Assert.Empty(queue);
    }

    private sealed class FakeSource : IReadingSnapshotSource
    {
        internal bool HasChanges { get; set; }
        internal int ApplyCount { get; private set; }
        public event Action? Changed;

        public bool ApplyLatest()
        {
            ApplyCount++;
            return HasChanges;
        }

        internal void Raise() => Changed?.Invoke();
    }
}

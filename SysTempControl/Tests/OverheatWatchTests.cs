namespace SysTempControl.Tests;

public sealed class OverheatWatchTests
{
    private static readonly DateTime Start = new(2026, 12, 9, 12, 0, 0);
    private static readonly TimeSpan Duration = TimeSpan.FromMinutes(5);

    [Fact]
    public void TriggersOnlyAfterSustainedHeat()
    {
        var watch = new OverheatWatch();

        Assert.False(watch.Update(Start, hot: true, Duration));
        Assert.False(watch.Update(Start.AddMinutes(4), hot: true, Duration));
        Assert.True(watch.Update(Start.AddMinutes(5), hot: true, Duration));
    }

    [Fact]
    public void CooldownResetsTheCountdown()
    {
        var watch = new OverheatWatch();

        Assert.False(watch.Update(Start, hot: true, Duration));
        Assert.False(watch.Update(Start.AddMinutes(3), hot: true, Duration));
        Assert.False(watch.Update(Start.AddMinutes(4), hot: false, Duration));
        Assert.False(watch.Update(Start.AddMinutes(9), hot: true, Duration));
        Assert.True(watch.Update(Start.AddMinutes(14), hot: true, Duration));
    }

    [Fact]
    public void ShortSpikeNeverTriggers()
    {
        var watch = new OverheatWatch();

        Assert.False(watch.Update(Start, hot: true, Duration));
        Assert.False(watch.Update(Start.AddSeconds(30), hot: false, Duration));
        Assert.False(watch.Update(Start.AddMinutes(10), hot: true, Duration));
        Assert.False(watch.Update(Start.AddMinutes(10).AddSeconds(30), hot: false, Duration));
    }
}

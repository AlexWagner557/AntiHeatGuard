namespace SysTempControl.Tests;

public sealed class FanControlEngineTests
{
    [Fact]
    public void StaticPresetHasPriorityThenDisabledRuleUsesBaseline()
    {
        var fan = Fan();
        var backend = new FakeBackend();
        var percentages = new List<float?>();
        var rule = new FanRule
        {
            FanId = fan.Id,
            SensorId = "cpu",
            Enabled = true,
            BaselinePercent = 40
        };
        var engine = new FanControlEngine([fan], backend,
            (_, percent) => percentages.Add(percent), null);
        engine.Configure([rule], _ => 100);
        engine.SetStaticSpeeds(new Dictionary<string, int> { [fan.Id] = 65 });

        engine.Update(DateTime.Now);
        engine.Update(DateTime.Now);

        Assert.Equal([65], backend.Applied);
        Assert.Equal([65f], percentages);
        Assert.Equal(0, backend.MsiReleases);

        rule.Enabled = false;
        engine.SetStaticSpeeds(null);
        engine.Update(DateTime.Now);
        Assert.Equal(0, backend.MsiReleases);
        Assert.Equal([65f, 40f], percentages);
    }

    [Fact]
    public void DisabledBoostReturnsToBaselineWithoutReleasingOrRewriting()
    {
        var fan = Fan();
        var backend = new FakeBackend();
        var percentages = new List<float?>();
        var rule = new FanRule
        {
            FanId = fan.Id,
            SensorId = "cpu",
            Enabled = true,
            BaselinePercent = 40,
            EnterTemp = 75,
            FullSpeedTemp = 100,
            MinPercent = 60,
            MaxPercent = 100,
            ArmSeconds = 0,
            DropConfirmSeconds = 0,
            RampUpSeconds = 0,
            RampDownSeconds = 0
        };
        var engine = new FanControlEngine([fan], backend,
            (_, percent) => percentages.Add(percent), null);
        engine.Configure([rule], _ => 100);
        var now = DateTime.Now;
        engine.Update(now);
        engine.Update(now.AddMilliseconds(1));
        Assert.Equal(100, backend.Applied[^1]);

        rule.Enabled = false;
        engine.Configure([rule], _ => 100);
        engine.Update(now.AddSeconds(1));
        engine.Update(now.AddSeconds(2));

        Assert.Equal([40, 100, 40], backend.Applied);
        Assert.Equal([40f, 100f, 40f], percentages);
        Assert.Equal(0, backend.MsiReleases);
    }

    [Fact]
    public void DisabledBoostWithZeroBaselineReleasesHardwareControl()
    {
        var fan = Fan();
        var backend = new FakeBackend();
        var percentages = new List<float?>();
        var rule = new FanRule
        {
            FanId = fan.Id,
            SensorId = "cpu",
            Enabled = true,
            BaselinePercent = 40,
            EnterTemp = 75,
            FullSpeedTemp = 100,
            MinPercent = 60,
            MaxPercent = 100,
            ArmSeconds = 0,
            DropConfirmSeconds = 0,
            RampUpSeconds = 0,
            RampDownSeconds = 0
        };
        var engine = new FanControlEngine([fan], backend,
            (_, percent) => percentages.Add(percent), null);
        engine.Configure([rule], _ => 100);
        var now = DateTime.Now;
        engine.Update(now);
        engine.Update(now.AddMilliseconds(1));

        rule.Enabled = false;
        rule.BaselinePercent = 0;
        engine.Configure([rule], _ => 100);
        engine.Update(DateTime.Now.AddSeconds(1));

        Assert.Equal([40, 100], backend.Applied);
        Assert.Equal([40f, 100f, null], percentages);
        Assert.Equal(1, backend.MsiReleases);
    }

    [Fact]
    public void DynamicBaselineAndRampUseInjectedTemperature()
    {
        var fan = Fan();
        var backend = new FakeBackend();
        var rule = new FanRule
        {
            FanId = fan.Id,
            SensorId = "cpu",
            Enabled = true,
            BaselinePercent = 35,
            EnterTemp = 75,
            FullSpeedTemp = 100,
            MinPercent = 60,
            MaxPercent = 100,
            ArmSeconds = 0,
            DropConfirmSeconds = 0,
            RampUpSeconds = 0,
            RampDownSeconds = 0
        };
        var engine = new FanControlEngine([fan], backend, (_, _) => { }, null);
        engine.Configure([rule], _ => 50);
        var now = DateTime.Now;

        engine.Update(now);
        engine.Update(now.AddSeconds(1));
        Assert.Equal([35], backend.Applied);

        engine.Configure([rule], _ => 100);
        engine.Update(now.AddSeconds(2));
        engine.Update(now.AddSeconds(3));
        Assert.Equal(100, backend.Applied[^1]);
    }

    [Fact]
    public void FailedHardwareWriteDoesNotPublishPercent()
    {
        var fan = Fan();
        var backend = new FakeBackend { ApplyResult = false };
        var published = false;
        var engine = new FanControlEngine([fan], backend, (_, _) => published = true, null);
        engine.Configure([new FanRule
        {
            FanId = fan.Id,
            SensorId = "cpu",
            Enabled = false,
            BaselinePercent = 70
        }], _ => null);

        engine.Update(DateTime.Now);

        Assert.False(published);
        Assert.Equal(0, backend.MsiReleases);
    }

    private static FanReading Fan() => new()
    {
        Id = "msi-fan:1",
        DisplayName = "Fan 1",
        ShortName = "Fan1",
        Controllable = true
    };

    private sealed class FakeBackend : IFanControlBackend
    {
        internal List<int> Applied { get; } = [];
        internal int MsiReleases { get; private set; }
        internal bool ApplyResult { get; set; } = true;

        public int FanNumberOf(FanReading fan) => 1;

        public bool TryApply(FanReading fan, int fanNumber, int percent, out string error)
        {
            if (ApplyResult) Applied.Add(percent);
            error = ApplyResult ? "" : "synthetic";
            return ApplyResult;
        }

        public bool ReleaseMsi(out string error)
        {
            MsiReleases++;
            error = "";
            return true;
        }

        public bool ReleaseLhm(FanReading fan) => true;
    }
}

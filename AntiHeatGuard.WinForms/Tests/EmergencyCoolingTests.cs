namespace SysTempControl.Tests;

public sealed class EmergencyCoolingTests
{
    private static SensorReading Sensor(SensorGroup group) => new()
    {
        Id = group.ToString(), DisplayName = group.ToString(), ShortName = group.ToString(),
        Group = group, Enabled = false, Thresholds = []
    };

    private static FanReading Fan(string id, bool controllable = true) => new()
    {
        Id = id, DisplayName = id, ShortName = id, Controllable = controllable, Enabled = false
    };

    [Theory]
    [InlineData(SensorGroup.Cpu, 95)]
    [InlineData(SensorGroup.GpuDiscrete, 101)]
    [InlineData(SensorGroup.Memory, 101)]
    [InlineData(SensorGroup.Storage, 101)]
    public void HiddenSensorsUseInclusiveThresholds(SensorGroup group, float threshold)
    {
        var monitor = new EmergencyCooling([Sensor(group)], null);
        monitor.CheckForHeat([null]);
        monitor.CheckForHeat([float.PositiveInfinity]);
        monitor.CheckForHeat([threshold - 0.01f]);
        Assert.False(monitor.IsActive);
        monitor.CheckForHeat([threshold]);
        Assert.True(monitor.IsActive);
    }

    [Fact]
    public void RecoveryNeedsThirtyContinuousSecondsAndAllHotSensors()
    {
        var monitor = new EmergencyCooling([Sensor(SensorGroup.Cpu), Sensor(SensorGroup.Storage)], null);
        var changes = new List<bool>();
        monitor.Changed += () => changes.Add(monitor.IsActive);
        void Sample(int seconds, float? cpu, float? disk)
        {
            monitor.CheckForHeat([cpu]);
            monitor.CheckForHeat([disk], 1);
            monitor.CheckRecovery([cpu, disk], seconds * 1000L);
        }

        Sample(0, 50, 101);
        Assert.True(monitor.IsActive);
        Sample(1, 96, 101);
        for (int i = 2; i <= 32; i += 2) Sample(i, null, 70);
        Assert.True(monitor.IsActive);
        for (int i = 33; i <= 61; i += 2) Sample(i, 94, 94);
        Sample(62, 90, 95);
        Assert.True(monitor.IsActive);
        for (int i = 63; i <= 91; i += 2) Sample(i, 94, 94);
        Sample(92, 94, 94);
        Assert.True(monitor.IsActive);
        Sample(93, 94, 94);
        Assert.False(monitor.IsActive);
        Assert.Equal([true, false], changes);
    }

    [Fact]
    public void SleepOrMissingHotSensorCannotFinishRecovery()
    {
        var monitor = new EmergencyCooling([Sensor(SensorGroup.Cpu), Sensor(SensorGroup.GpuDiscrete)], null);
        monitor.CheckForHeat([95, null]);
        monitor.CheckRecovery([70, null], 0);
        monitor.CheckRecovery([70, null], 90_000);
        Assert.True(monitor.IsActive);
        for (int i = 92; i <= 118; i += 2) monitor.CheckRecovery([80, null], i * 1000L);
        monitor.CheckRecovery([float.NaN, null], 120_000);
        Assert.True(monitor.IsActive);
        for (int i = 122; i <= 152; i += 2) monitor.CheckRecovery([80, null], i * 1000L);
        Assert.False(monitor.IsActive);
    }

    [Fact]
    public void EmergencyOverridesEveryModeAndResumesLatestProfile()
    {
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu"), Fan("gpu"), Fan("extra"), Fan("read-only", false)],
            backend, (_, _) => { }, null);
        var now = DateTime.UtcNow;
        engine.Configure([new FanRule { FanId = "cpu", Enabled = false, BaselinePercent = 30 }], _ => 40);
        engine.SetStaticSpeeds(new Dictionary<string, int> { ["gpu"] = 42 });
        engine.Update(now);
        Assert.Equal(["cpu:30", "gpu:42"], backend.Writes);
        backend.Writes.Clear();
        engine.Update(now, true);
        Assert.Equal(["cpu:100", "gpu:100", "extra:100"], backend.Writes);
        backend.Writes.Clear();

        engine.Configure([new FanRule { FanId = "cpu", Enabled = false, BaselinePercent = 60 }], _ => 50);
        engine.SetStaticSpeeds(new Dictionary<string, int> { ["gpu"] = 55 });
        engine.Update(now.AddSeconds(2), true);
        Assert.Empty(backend.Writes);
        engine.Update(now.AddSeconds(35));
        Assert.Equal(["cpu:60", "gpu:55", "extra:auto"], backend.Writes);
        Assert.Equal(0, backend.MsiReleases);
        engine.ReleaseControls();
        Assert.Equal(1, backend.MsiReleases);
    }

    [Fact]
    public void DynamicRecoveryRampsFromFullSpeedWithoutArmingAgain()
    {
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu")], backend, (_, _) => { }, null);
        engine.Configure([new FanRule
        {
            FanId = "cpu", Enabled = true, ArmSeconds = 60, RampDownSeconds = 10,
            EnterTemp = 60, FullSpeedTemp = 100, BaselinePercent = 30, MinPercent = 30, MaxPercent = 50
        }], _ => 80);
        var now = DateTime.UtcNow;
        engine.Update(now, true);
        engine.Update(now.AddSeconds(31));
        engine.Update(now.AddSeconds(36));
        engine.Update(now.AddSeconds(41));
        Assert.Equal(["cpu:100", "cpu:70", "cpu:40"], backend.Writes);
    }

    [Fact]
    public void LogReportsMeasuredPeaksPerFanAndResetsBetweenEmergencies()
    {
        var log = new List<string>();
        var engine = new FanControlEngine([Fan("sensor", false), Fan("cpu"), Fan("gpu")],
            new Backend(), (_, _) => { }, log.Add);
        engine.Update(DateTime.UtcNow, true);
        engine.RecordEmergencyRpms([9999, 5180, 4700]);
        engine.RecordEmergencyRpms([null, 5010, 5520]);
        engine.RecordEmergencyRpms([null, float.NaN, null]);
        engine.Update(DateTime.UtcNow, false);
        Assert.Equal(2, log.Count);
        Assert.Contains("cpu, максимум по тахометру: 5180", log[0]);
        Assert.Contains("gpu, максимум по тахометру: 5520", log[1]);

        log.Clear();
        engine.Update(DateTime.UtcNow, true);
        engine.RecordEmergencyRpms([null, 4020, null]);
        engine.ReleaseControls();
        Assert.Contains("4020", log[0]);
        Assert.Contains("нет показаний", log[1]);
    }

    [Fact]
    public void FailedFanIsRetriedWhileOtherFansStillReachMaximum()
    {
        var backend = new Backend { FailCpu = true };
        var engine = new FanControlEngine([Fan("cpu"), Fan("gpu")], backend, (_, _) => { }, null);
        engine.Update(DateTime.UtcNow, true);
        Assert.Equal(["gpu:100"], backend.Writes);
        backend.FailCpu = false;
        engine.Update(DateTime.UtcNow, true);
        Assert.Equal(["gpu:100", "cpu:100"], backend.Writes);
    }

    [Fact]
    public async Task EmergencyWakesFanLoopWithoutWaitingForNextPeriodicTick()
    {
        var monitor = new EmergencyCooling([Sensor(SensorGroup.Cpu)], null);
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu"), Fan("gpu")], backend, (_, _) => { }, null);
        var applied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loop = new SensorPollLoop(() =>
        {
            engine.Update(DateTime.UtcNow, monitor.IsActive);
            applied.TrySetResult();
        }, engine.ReleaseControls, null);
        monitor.Changed += loop.RequestUpdate;
        loop.Start(60_000);
        try
        {
            monitor.CheckForHeat([95]);
            await applied.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(["cpu:100", "gpu:100"], backend.Writes);
        }
        finally
        {
            monitor.Changed -= loop.RequestUpdate;
            await loop.StopAsync();
        }
        Assert.Equal(1, backend.MsiReleases);
    }

    [Fact]
    public void CoolerBoostPreservesCurvesUntilTheCurrentProfileIsReady()
    {
        byte flags = 6;
        int reads = 0;
        var backend = new Backend();
        var boost = new MsiCoolerBoost(() => { reads++; return flags; }, value =>
        {
            flags = value;
            backend.Writes.Add($"boost:{value:X2}");
        }, null);
        var published = new List<float?>();
        var engine = new FanControlEngine([Fan("cpu"), Fan("gpu"), Fan("extra")], backend,
            (i, p) => { if (i == 0) published.Add(p); }, null, boost);
        var now = DateTime.UtcNow;
        engine.SetStaticSpeeds(new Dictionary<string, int> { ["cpu"] = 35, ["gpu"] = 30 });
        engine.Update(now);
        Assert.Equal(0, reads);
        engine.Update(now, true);
        engine.SetStaticSpeeds(new Dictionary<string, int> { ["cpu"] = 52, ["gpu"] = 30 });
        engine.Update(now.AddSeconds(2), true);
        Assert.Equal(["cpu:35", "gpu:30", "boost:86", "extra:100"], backend.Writes);
        flags = 0x87;
        engine.Update(now.AddSeconds(33));
        Assert.Equal(["cpu:35", "gpu:30", "boost:86", "extra:100", "cpu:52", "extra:auto", "boost:07"],
            backend.Writes);
        Assert.Equal([35f, 100f, 52f], published);
        var count = reads;
        engine.Update(now.AddSeconds(35));
        Assert.Equal(count, reads);
    }

    [Fact]
    public void ManualCoolerBoostRemainsOnAfterRecoveryAndExit()
    {
        var writes = new List<byte>();
        var boost = new MsiCoolerBoost(() => 0x86, writes.Add, null);
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu")], backend, (_, _) => { }, null, boost);
        engine.Update(DateTime.UtcNow, true);
        engine.Update(DateTime.UtcNow);
        engine.Update(DateTime.UtcNow, true);
        engine.ReleaseControls();
        Assert.Empty(writes);
        Assert.Empty(backend.Writes);
    }

    [Fact]
    public void FailedCoolerBoostReadFallsBackToFullSpeedWithoutFlagWrite()
    {
        var writes = new List<byte>();
        var boost = new MsiCoolerBoost(() => throw new InvalidOperationException(), writes.Add, null);
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu"), Fan("gpu")], backend, (_, _) => { }, null, boost);
        engine.Update(DateTime.UtcNow, true);
        engine.Update(DateTime.UtcNow, true);
        engine.ReleaseControls();
        Assert.Empty(writes);
        Assert.Equal(["cpu:100", "gpu:100"], backend.Writes);
    }

    [Fact]
    public void ManualSwitchOffDuringEmergencyUsesCurvesUntilTheNextEmergency()
    {
        byte flags = 6;
        var backend = new Backend();
        var boost = new MsiCoolerBoost(() => flags, value => flags = value, null);
        var engine = new FanControlEngine([Fan("cpu")], backend, (_, _) => { }, null, boost);
        engine.Update(DateTime.UtcNow, true);
        Assert.Equal(0x86, flags);
        flags = 6;
        engine.Update(DateTime.UtcNow, true);
        Assert.Equal(["cpu:100"], backend.Writes);
        Assert.Equal(6, flags);
        engine.Update(DateTime.UtcNow);
        engine.Update(DateTime.UtcNow, true);
        Assert.Equal(0x86, flags);
        engine.ReleaseControls();
        Assert.Equal(6, flags);
    }

    [Fact]
    public void LostWriteResponseStillRestoresBoostAndRetriesFailedExit()
    {
        byte flags = 6;
        int writes = 0;
        var boost = new MsiCoolerBoost(() => flags, value =>
        {
            writes++;
            if (writes == 2) throw new InvalidOperationException();
            flags = value;
            if (writes == 1) throw new InvalidOperationException();
        }, null);
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu")], backend, (_, _) => { }, null, boost);
        engine.Update(DateTime.UtcNow, true);
        Assert.Equal(["cpu:100"], backend.Writes);
        engine.ReleaseControls();
        Assert.Equal(6, flags);
        Assert.Equal(3, writes);
    }

    [Fact]
    public void DynamicProfileRampsFromBoostEvenWithAnUnchangedUnderlyingCurve()
    {
        byte flags = 6;
        var boost = new MsiCoolerBoost(() => flags, value => flags = value, null);
        var backend = new Backend();
        var engine = new FanControlEngine([Fan("cpu")], backend, (_, _) => { }, null, boost);
        engine.Configure([new FanRule
        {
            FanId = "cpu", Enabled = true, ArmSeconds = 60, RampDownSeconds = 10,
            EnterTemp = 60, FullSpeedTemp = 100, BaselinePercent = 30, MinPercent = 30, MaxPercent = 50
        }], _ => 80);
        var now = DateTime.UtcNow;
        engine.Update(now, true);
        Assert.Empty(backend.Writes);
        engine.Update(now.AddSeconds(31));
        engine.Update(now.AddSeconds(36));
        engine.Update(now.AddSeconds(41));
        Assert.Equal(["cpu:100", "cpu:70", "cpu:40"], backend.Writes);
        Assert.Equal(6, flags);
    }

    [Fact]
    public void DelayedConfirmationDoesNotRepeatTheCommand()
    {
        var reads = new Queue<byte>([6, 6, 0x86, 0x86, 6]);
        var writes = new List<byte>();
        var boost = new MsiCoolerBoost(reads.Dequeue, writes.Add, null);
        Assert.True(boost.TryEnable());
        Assert.True(boost.TryRestore());
        Assert.Equal([0x86, 6], writes);
    }

    [Fact]
    public void FailedRecoveryIsRetriedWithoutPublishingTheProfilePrematurely()
    {
        byte flags = 6;
        bool fail = false;
        var boost = new MsiCoolerBoost(() => flags, value =>
        {
            if (fail) throw new InvalidOperationException();
            flags = value;
        }, null);
        var published = new List<float?>();
        var engine = new FanControlEngine([Fan("cpu")], new Backend(), (_, p) => published.Add(p), null, boost);
        engine.SetStaticSpeeds(new Dictionary<string, int> { ["cpu"] = 35 });
        engine.Update(DateTime.UtcNow, true);
        fail = true;
        engine.Update(DateTime.UtcNow);
        Assert.Equal([100f], published);
        fail = false;
        engine.Update(DateTime.UtcNow);
        Assert.Equal([100f, 35f], published);
        Assert.Equal(6, flags);
    }

    private sealed class Backend : IFanControlBackend
    {
        internal List<string> Writes { get; } = [];
        internal int MsiReleases { get; private set; }
        internal bool FailCpu { get; set; }
        public int FanNumberOf(FanReading fan) => fan.Id switch { "cpu" => 1, "gpu" => 2, _ => -1 };
        public bool TryApply(FanReading fan, int fanNumber, int percent, out string error)
        {
            if (FailCpu && fan.Id == "cpu") throw new InvalidOperationException("test failure");
            error = "";
            Writes.Add($"{fan.Id}:{percent}");
            return true;
        }
        public bool ReleaseMsi(out string error)
        {
            error = "";
            MsiReleases++;
            return true;
        }
        public bool ReleaseLhm(FanReading fan)
        {
            Writes.Add($"{fan.Id}:auto");
            return true;
        }
    }
}

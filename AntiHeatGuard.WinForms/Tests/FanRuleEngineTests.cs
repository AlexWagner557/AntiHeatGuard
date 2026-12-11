namespace SysTempControl.Tests;

public sealed class FanRuleEngineTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0);

    private static FanRule Rule() => new()
    {
        EnterTemp = 90,
        FullSpeedTemp = 100,
        ArmSeconds = 10,
        DropConfirmSeconds = 0,
        ReleaseSeconds = 60,
        RampUpSeconds = 0,
        RampDownSeconds = 0,
        MinPercent = 60,
        MaxPercent = 100
    };

    [Fact]
    public void SpikeShorterThanArmSecondsNeverAppliesControl()
    {
        var engine = new FanRuleEngine(Rule());

        Assert.Equal(FanPhase.Arming, engine.Evaluate(Start, 95).Phase);
        Assert.False(engine.Evaluate(Start.AddSeconds(1), 95).ApplyControl);
        var cooled = engine.Evaluate(Start.AddSeconds(2), 70);
        Assert.Equal(FanPhase.Idle, cooled.Phase);
        Assert.False(cooled.ApplyControl);

        // Новый всплеск начинает отсчёт заново.
        Assert.Equal(FanPhase.Arming, engine.Evaluate(Start.AddSeconds(3), 95).Phase);
        Assert.False(engine.Evaluate(Start.AddSeconds(12), 95).ApplyControl);
        var boosted = engine.Evaluate(Start.AddSeconds(13), 95);
        Assert.Equal(FanPhase.Boost, boosted.Phase);
        Assert.True(boosted.ApplyControl);
    }

    [Fact]
    public void SustainedHeatBoostsAfterArmSeconds()
    {
        var engine = new FanRuleEngine(Rule());

        Assert.False(engine.Evaluate(Start, 95).ApplyControl);
        Assert.False(engine.Evaluate(Start.AddSeconds(9), 95).ApplyControl);

        var decision = engine.Evaluate(Start.AddSeconds(10), 95);
        Assert.Equal(FanPhase.Boost, decision.Phase);
        Assert.True(decision.ApplyControl);
        Assert.Equal(80f, decision.Percent);
    }

    [Fact]
    public void CoolingHoldsBoostThenReleases()
    {
        var engine = new FanRuleEngine(Rule());
        engine.Evaluate(Start, 95);
        engine.Evaluate(Start.AddSeconds(10), 95);

        var cooled = engine.Evaluate(Start.AddSeconds(11), 70);
        Assert.Equal(FanPhase.Cooling, cooled.Phase);
        Assert.True(cooled.ApplyControl);
        // Во время удержания сохраняется скорость, достигнутая перед падением температуры.
        Assert.Equal(80f, cooled.Percent);

        var held = engine.Evaluate(Start.AddSeconds(70), 70);
        Assert.Equal(FanPhase.Cooling, held.Phase);
        Assert.True(held.ApplyControl);

        var released = engine.Evaluate(Start.AddSeconds(71), 70);
        Assert.Equal(FanPhase.Idle, released.Phase);
        Assert.False(released.ApplyControl);
    }

    [Fact]
    public void ReheatDuringCoolingResetsReleaseTimer()
    {
        var engine = new FanRuleEngine(Rule());
        engine.Evaluate(Start, 95);
        engine.Evaluate(Start.AddSeconds(10), 95);
        engine.Evaluate(Start.AddSeconds(11), 70);

        var reheated = engine.Evaluate(Start.AddSeconds(20), 95);
        Assert.Equal(FanPhase.Boost, reheated.Phase);
        Assert.Equal(80f, reheated.Percent);

        engine.Evaluate(Start.AddSeconds(21), 70);
        var held = engine.Evaluate(Start.AddSeconds(80), 70);
        Assert.Equal(FanPhase.Cooling, held.Phase);
        Assert.True(held.ApplyControl);

        var released = engine.Evaluate(Start.AddSeconds(81), 70);
        Assert.Equal(FanPhase.Idle, released.Phase);
        Assert.False(released.ApplyControl);
    }

    [Fact]
    public void BaselineAppliesInsteadOfReleaseWhenConfigured()
    {
        var rule = Rule();
        rule.BaselinePercent = 40;
        var engine = new FanRuleEngine(rule);

        // Покой: не заводской автомат, а базовая скорость.
        var idle = engine.Evaluate(Start, 70);
        Assert.Equal(FanPhase.Idle, idle.Phase);
        Assert.True(idle.ApplyControl);
        Assert.Equal(40f, idle.Percent);

        // Набор нагрева: база держится до входа в усиление.
        Assert.Equal(FanPhase.Arming, engine.Evaluate(Start.AddSeconds(1), 95).Phase);
        var arming = engine.Evaluate(Start.AddSeconds(5), 95);
        Assert.True(arming.ApplyControl);
        Assert.Equal(40f, arming.Percent);

        // Усиление и возврат на базу после удержания.
        var boosted = engine.Evaluate(Start.AddSeconds(11), 95);
        Assert.Equal(FanPhase.Boost, boosted.Phase);
        Assert.Equal(80f, boosted.Percent);

        engine.Evaluate(Start.AddSeconds(12), 70);
        var released = engine.Evaluate(Start.AddSeconds(72), 70);
        Assert.Equal(FanPhase.Idle, released.Phase);
        Assert.True(released.ApplyControl);
        Assert.Equal(40f, released.Percent);
    }

    [Fact]
    public void ZeroBaselineKeepsFactoryAutomatic()
    {
        var engine = new FanRuleEngine(Rule());

        var idle = engine.Evaluate(Start, 70);
        Assert.False(idle.ApplyControl);
        Assert.Equal(0f, idle.Percent);
    }

    [Fact]
    public void DropMustBeStableBeforeCoolingHoldStarts()
    {
        var rule = Rule();
        rule.BaselinePercent = 20;
        rule.ArmSeconds = 5;
        rule.DropConfirmSeconds = 5;
        rule.ReleaseSeconds = 90;
        var engine = new FanRuleEngine(rule);
        engine.Evaluate(Start, 95);
        Assert.Equal(80f, engine.Evaluate(Start.AddSeconds(5), 95).Percent);

        Assert.Equal(FanPhase.DropCheck, engine.Evaluate(Start.AddSeconds(6), 70).Phase);
        Assert.Equal(FanPhase.DropCheck, engine.Evaluate(Start.AddSeconds(10), 70).Phase);
        Assert.Equal(FanPhase.Boost, engine.Evaluate(Start.AddSeconds(11), 95).Phase);

        engine.Evaluate(Start.AddSeconds(12), 70);
        var cooling = engine.Evaluate(Start.AddSeconds(17), 70);
        Assert.Equal(FanPhase.Cooling, cooling.Phase);
        Assert.Equal(80f, cooling.Percent);
        Assert.Equal(FanPhase.Cooling, engine.Evaluate(Start.AddSeconds(106), 70).Phase);

        var idle = engine.Evaluate(Start.AddSeconds(107), 70);
        Assert.Equal(FanPhase.Idle, idle.Phase);
        Assert.Equal(20f, idle.Percent);
    }

    [Fact]
    public void LinearRampMovesUpAndDownOverConfiguredTime()
    {
        var rule = Rule();
        rule.BaselinePercent = 20;
        rule.ArmSeconds = 0;
        rule.DropConfirmSeconds = 0;
        rule.RampUpSeconds = 10;
        rule.RampDownSeconds = 10;
        var engine = new FanRuleEngine(rule);
        engine.Evaluate(Start, 95);

        Assert.Equal(20f, engine.Evaluate(Start.AddSeconds(1), 95).Percent);
        Assert.Equal(50f, engine.Evaluate(Start.AddSeconds(6), 95).Percent);
        Assert.Equal(80f, engine.Evaluate(Start.AddSeconds(11), 95).Percent);

        Assert.Equal(FanPhase.Cooling, engine.Evaluate(Start.AddSeconds(12), 70).Phase);
        Assert.Equal(FanPhase.RampingDown, engine.Evaluate(Start.AddSeconds(72), 70).Phase);
        Assert.Equal(50f, engine.Evaluate(Start.AddSeconds(77), 70).Percent);
        var idle = engine.Evaluate(Start.AddSeconds(82), 70);
        Assert.Equal(FanPhase.Idle, idle.Phase);
        Assert.Equal(20f, idle.Percent);
    }

    [Fact]
    public void SelectedEasingControlsTimedTransition()
    {
        var rule = Rule();
        rule.BaselinePercent = 20;
        rule.ArmSeconds = 0;
        rule.RampUpSeconds = 10;
        rule.EasingCurve = "easeInQuad";
        var engine = new FanRuleEngine(rule);
        engine.Evaluate(Start, 95);
        engine.Evaluate(Start.AddSeconds(1), 95);

        Assert.Equal(35f, engine.Evaluate(Start.AddSeconds(6), 95).Percent);
    }

    [Fact]
    public void RampInterpolatesBetweenMinAndMax()
    {
        var engine = new FanRuleEngine(Rule());

        Assert.Equal(60f, engine.Ramp(90));
        Assert.Equal(80f, engine.Ramp(95));
        Assert.Equal(100f, engine.Ramp(100));
        Assert.Equal(100f, engine.Ramp(110));
        Assert.Equal(60f, engine.Ramp(85));
    }

    [Fact]
    public void InvertedRangeReturnsMaxPercent()
    {
        var rule = Rule();
        rule.FullSpeedTemp = 85;
        var engine = new FanRuleEngine(rule);

        Assert.Equal(100f, engine.Ramp(95));
    }

    [Fact]
    public void MissingSensorCountsAsNotHot()
    {
        var engine = new FanRuleEngine(Rule());

        Assert.Equal(FanPhase.Idle, engine.Evaluate(Start, null).Phase);
        Assert.Equal(FanPhase.Arming, engine.Evaluate(Start.AddSeconds(1), 95).Phase);
        Assert.Equal(FanPhase.Idle, engine.Evaluate(Start.AddSeconds(2), null).Phase);
    }
}

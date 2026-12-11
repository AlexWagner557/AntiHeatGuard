namespace SysTempControl.Tests;

public sealed class ProfilesEditorStateTests
{
    [Fact]
    public void AddCopyClonesCurrentProfileAndDeleteKeepsOneItem()
    {
        var source = Profile("Исходный", 72, 96, 55, 90, 35);
        source.DropConfirmSeconds = 7;
        source.RampUpSeconds = 14;
        source.RampDownSeconds = 21;
        source.EasingCurve = "easeOutQuart";
        source.CpuBoostEnabled = false;
        source.GpuBoostEnabled = false;
        var state = new ProfilesEditorState([source]);
        state.CurrentIndex = 0;

        var copy = state.AddCopy();

        Assert.NotSame(source, copy);
        Assert.Equal("Новый режим", copy.Name);
        Assert.Equal(source.EnterTemp, copy.EnterTemp);
        Assert.Equal(source.FullSpeedTemp, copy.FullSpeedTemp);
        Assert.Equal(source.MinPercent, copy.MinPercent);
        Assert.Equal(source.MaxPercent, copy.MaxPercent);
        Assert.Equal(source.BaselinePercent, copy.BaselinePercent);
        Assert.Equal(source.DropConfirmSeconds, copy.DropConfirmSeconds);
        Assert.Equal(source.RampUpSeconds, copy.RampUpSeconds);
        Assert.Equal(source.RampDownSeconds, copy.RampDownSeconds);
        Assert.Equal(source.EasingCurve, copy.EasingCurve);
        Assert.Equal(source.CpuBoostEnabled, copy.CpuBoostEnabled);
        Assert.Equal(source.GpuBoostEnabled, copy.GpuBoostEnabled);
        Assert.Equal(1, state.CurrentIndex);
        Assert.Equal("Исходный", source.Name);

        Assert.Equal(0, state.DeleteCurrent());
        Assert.Equal(0, state.DeleteCurrent());
        Assert.Single(state.Items);
    }

    [Fact]
    public void CompleteNormalizesTemperaturesPercentagesAndNames()
    {
        var state = new ProfilesEditorState(
        [
            new CoolingProfile
            {
                Name = " ", EnterTemp = 80, FullSpeedTemp = 75,
                MinPercent = 20, MaxPercent = 10, BaselinePercent = 30,
                DropConfirmSeconds = -1, RampUpSeconds = 1000, RampDownSeconds = -5,
                EasingCurve = "unknown"
            },
            Profile("Режим 1", 70, 90, 50, 100, 40)
        ]);
        state.Items[0].Name = " ";
        state.Items[1].Name = "Режим 1";

        var result = state.Complete();

        Assert.Equal("Режим 1", result[0].Name);
        Assert.Equal("Режим 1 (2)", result[1].Name);
        Assert.Equal(85, result[0].FullSpeedTemp);
        Assert.Equal(30, result[0].MinPercent);
        Assert.Equal(30, result[0].MaxPercent);
        Assert.Equal(0, result[0].DropConfirmSeconds);
        Assert.Equal(600, result[0].RampUpSeconds);
        Assert.Equal(0, result[0].RampDownSeconds);
        Assert.Equal(EasingFunctions.Linear, result[0].EasingCurve);
        Assert.NotSame(state.Items[0], result[0]);
    }

    private static CoolingProfile Profile(string name, float enter, float full,
        float minimum, float maximum, float baseline) => new()
    {
        Name = name,
        EnterTemp = enter,
        FullSpeedTemp = full,
        MinPercent = minimum,
        MaxPercent = maximum,
        BaselinePercent = baseline,
        ArmSeconds = 10,
        ReleaseSeconds = 60
    };
}

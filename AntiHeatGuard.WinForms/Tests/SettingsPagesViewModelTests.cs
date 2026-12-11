namespace SysTempControl.Tests;

public sealed class SettingsPagesViewModelTests
{
    [Fact]
    public void LoadMapsSettingsWithoutInvokingActions()
    {
        var recorder = new ActionRecorder();
        var settings = new AppSettings
        {
            Language = "en",
            LoggingEnabled = true,
            Mode = "WidgetTray",
            WidgetStyle = "CompactH",
            WidgetTopMost = false,
            WidgetShadow = false,
            UiTransparency = false,
            UiAccent = "#112233",
            UiAccentOnly = true,
            Power = new PowerSettings
            {
                ShutdownAt = DateTime.Now.AddMinutes(47),
                KeepAwake = "M75",
                OverheatProtection = true,
                OverheatTemp = 105,
                OverheatSeconds = 420
            }
        };

        var pages = new SettingsPagesViewModel(settings, recorder.Actions);
        pages.Load(settings);

        Assert.Equal(0, recorder.TotalCalls);
        Assert.Equal("en", pages.General.Language);
        Assert.True(pages.General.LoggingEnabled);
        Assert.Equal("WidgetTray", pages.Widget.DisplayMode);
        Assert.Equal("CompactHorizontal", pages.Widget.WidgetStyle);
        Assert.False(pages.Widget.TopMost);
        Assert.False(pages.Widget.Shadow);
        Assert.True(pages.Power.IsShutdownCustom);
        Assert.InRange(pages.Power.ShutdownMinutes, 46, 47);
        Assert.True(pages.Power.IsAwakeCustom);
        Assert.Equal(75, pages.Power.AwakeMinutes);
        Assert.True(pages.Power.OverheatEnabled);
        Assert.Equal(105, pages.Power.OverheatTemp);
        Assert.Equal(7, pages.Power.OverheatMinutes);
        Assert.False(pages.Appearance.Transparency);
        Assert.Equal("#112233", pages.Appearance.Accent);
        Assert.True(pages.Appearance.AccentOnly);
    }

    [Fact]
    public void ChangedValuesInvokeActionsOnceAndUnchangedValuesDoNot()
    {
        var recorder = new ActionRecorder();
        var pages = new SettingsPagesViewModel(new AppSettings(), recorder.Actions);

        pages.General.Language = "en";
        pages.General.Language = "en";
        pages.General.LoggingEnabled = true;
        pages.Widget.DisplayMode = "Widget";
        pages.Widget.WidgetStyle = "CompactVertical";
        pages.Widget.TopMost = false;
        pages.Widget.Shadow = false;
        pages.Appearance.Transparency = false;
        pages.Appearance.Accent = "#AABBCC";
        pages.Appearance.AccentOnly = true;

        Assert.Equal(["en"], recorder.Languages);
        Assert.Equal([true], recorder.Logging);
        Assert.Equal(["Widget"], recorder.DisplayModes);
        Assert.Equal(["CompactVertical"], recorder.WidgetStyles);
        Assert.Equal([false], recorder.TopMost);
        Assert.Equal([false], recorder.WidgetShadow);
        Assert.Equal([false], recorder.Transparency);
        Assert.Equal(["#AABBCC"], recorder.Accents);
        Assert.Equal([true], recorder.AccentOnly);
    }

    [Fact]
    public void CustomPowerModesApplyCurrentAndEditedMinutes()
    {
        var recorder = new ActionRecorder();
        var pages = new SettingsPagesViewModel(new AppSettings(), recorder.Actions);

        pages.Power.ShutdownMinutes = 47;
        pages.Power.ShutdownMode = "Custom";
        pages.Power.ShutdownMinutes = 52;
        pages.Power.AwakeMinutes = 75;
        pages.Power.AwakeMode = "Custom";
        pages.Power.AwakeMinutes = 90;

        Assert.Equal([47, 52], recorder.ShutdownMinutes);
        Assert.Equal(["M75", "M90"], recorder.KeepAwakeModes);
        Assert.True(pages.Power.IsShutdownCustom);
        Assert.True(pages.Power.IsAwakeCustom);
    }

    [Fact]
    public void OverheatChangesAlwaysSendCompleteConfiguration()
    {
        var recorder = new ActionRecorder();
        var pages = new SettingsPagesViewModel(new AppSettings(), recorder.Actions);

        pages.Power.OverheatEnabled = true;
        pages.Power.OverheatTemp = 108;
        pages.Power.OverheatMinutes = 7;

        Assert.Equal(3, recorder.Overheat.Count);
        Assert.Equal((true, 100f, 300), recorder.Overheat[0]);
        Assert.Equal((true, 108f, 300), recorder.Overheat[1]);
        Assert.Equal((true, 108f, 420), recorder.Overheat[2]);
    }

    private sealed class ActionRecorder
    {
        internal List<string> Languages { get; } = [];
        internal List<bool> Logging { get; } = [];
        internal List<string> DisplayModes { get; } = [];
        internal List<string> WidgetStyles { get; } = [];
        internal List<bool> TopMost { get; } = [];
        internal List<bool> WidgetShadow { get; } = [];
        internal List<int> ShutdownMinutes { get; } = [];
        internal List<string> KeepAwakeModes { get; } = [];
        internal List<(bool Enabled, float Temperature, int Seconds)> Overheat { get; } = [];
        internal List<bool> Transparency { get; } = [];
        internal List<string> Accents { get; } = [];
        internal List<bool> AccentOnly { get; } = [];

        internal SettingsActions Actions => new(
            Languages.Add, Logging.Add, DisplayModes.Add, WidgetStyles.Add, TopMost.Add,
            WidgetShadow.Add, ShutdownMinutes.Add, KeepAwakeModes.Add,
            (enabled, temperature, seconds) => Overheat.Add((enabled, temperature, seconds)),
            Transparency.Add, Accents.Add, AccentOnly.Add);

        internal int TotalCalls => Languages.Count + Logging.Count + DisplayModes.Count
            + WidgetStyles.Count + TopMost.Count + WidgetShadow.Count
            + ShutdownMinutes.Count + KeepAwakeModes.Count
            + Overheat.Count + Transparency.Count + Accents.Count + AccentOnly.Count;
    }
}

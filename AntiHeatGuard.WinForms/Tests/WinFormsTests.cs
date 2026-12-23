namespace SysTempControl.Tests;

public sealed class WinFormsTests
{
    [Theory]
    [InlineData("ru", "Режим:", "Настройки…", "Выход")]
    [InlineData("en", "Mode:", "Settings…", "Exit")]
    public Task MenuLocalizesChoicesAndDispatchesActions(string language, string modeLabel, string settingsLabel, string exitLabel) =>
        RunStaAsync(() =>
        {
            var reading = SettingsTests.Reading("cpu");
            var settings = new AppSettings { Profiles = ProfileLibrary.Defaults() };
            string? fanMode = null;
            var sensorSelections = 0;
            var exits = 0;
            var commands = new TrayMenuCommands((item, enabled) =>
            {
                Assert.Same(reading, item);
                Assert.False(enabled);
                sensorSelections++;
            }, (_, _) => { }, mode => fanMode = mode, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, () => exits++);

            using var menu = new TrayMenu(Strings.Load(language))
                .Build([reading], [], settings, "", commands);

            Assert.Equal("cpu", menu.Items[0].Text);
            var modes = Assert.IsType<ToolStripMenuItem>(menu.Items[1]);
            Assert.StartsWith(modeLabel, modes.Text);
            Assert.Equal(settingsLabel, menu.Items[6].Text);
            Assert.Equal(exitLabel, menu.Items[^1].Text);
            menu.Items[0].PerformClick();
            modes.DropDownItems[1].PerformClick();
            menu.Items[^1].PerformClick();

            Assert.Equal(1, sensorSelections);
            Assert.Equal(settings.Profiles[1].Name, fanMode);
            Assert.False(Assert.IsType<ToolStripMenuItem>(modes.DropDownItems[0]).Checked);
            Assert.True(Assert.IsType<ToolStripMenuItem>(modes.DropDownItems[1]).Checked);
            Assert.Equal(1, exits);
        });

    [Fact]
    public Task SettingsFormBuildsAndPaintsWithoutErrors() =>
        RunStaAsync(() =>
        {
            var reading = SettingsTests.Reading("cpu");
            var settings = new AppSettings { Profiles = ProfileLibrary.Defaults() };
            var commands = new TrayMenuCommands((_, _) => { }, (_, _) => { }, _ => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, () => { }, () => { }, () => { }, () => { }, () => { }, _ => { }, _ => { }, () => { });

            using var form = new SettingsForm(Strings.Load("ru"), settings, [reading], [],
                DisplayMode.TrayAndWidget, ProfileLibrary.Optimal, commands, _ => { });

            Assert.False(form.IsDisposed);
            Assert.NotEmpty(form.Controls);
        });

    [Theory]
    [InlineData("CompactH")]
    [InlineData("CompactV")]
    public Task HiddenWidgetUsesTheExpectedWidthForItsLayout(string style) =>
        RunStaAsync(() =>
        {
            var reading = SettingsTests.Reading("Temperature");
            SensorReading[] rows = [reading];
            using var widget = new WidgetForm(() => rows, null, _ => { }, style);
            Assert.False(widget.Visible);

            var original = widget.ClientSize;
            reading.Temperature = 100;
            widget.RefreshData();
            if (style == "CompactH")
                Assert.Equal(original, widget.ClientSize);
            else
                Assert.True(widget.ClientSize.Width > original.Width);
            Assert.Equal(original.Height, widget.ClientSize.Height);

            var region = widget.Region;
            widget.RefreshData();
            Assert.Same(region, widget.Region);

            reading.Temperature = null;
            widget.RefreshData();
            Assert.Equal(original, widget.ClientSize);
        });

    private static Task RunStaAsync(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                action();
                completion.TrySetResult();
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}

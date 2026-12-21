using System.Text.Json;
using System.Xml.Linq;

namespace SysTempControl.Tests;

public sealed class ScheduleSettingsTests
{
    [Theory]
    [InlineData("00:00", true)]
    [InlineData("08:05", true)]
    [InlineData("23:59", true)]
    [InlineData("24:00", false)]
    [InlineData("8:00", false)]
    [InlineData("08:60", false)]
    [InlineData("", false)]
    public void ScheduleTimeAcceptsOnlyHoursAndMinutes(string value, bool expected) =>
        Assert.Equal(expected, ScheduleTime.TryParse(value, out _));

    [Fact]
    public void EditorClonesInputAndNormalizesDuplicateIds()
    {
        var original = new ScheduledProgram { Id = "same", Name = "One", Path = "one.exe" };
        var editor = new ScheduleEditorState([original, original.Clone()]);
        original.Name = "Changed";

        Assert.Equal(2, editor.Items.Count);
        Assert.Equal("One", editor.Items[0].Name);
        Assert.NotEqual(editor.Items[0].Id, editor.Items[1].Id);
    }

    [Fact]
    public void EditorValidatesAndReturnsClones()
    {
        var editor = new ScheduleEditorState([]);
        var program = editor.Add();
        Assert.Null(editor.Complete());

        program.Name = "Update";
        program.Path = @"C:\Tools\update.exe";
        program.Time = "08:30";
        var completed = editor.Complete();

        Assert.NotNull(completed);
        Assert.Single(completed);
        Assert.NotSame(program, completed[0]);
        editor.DeleteCurrent();
        Assert.Equal(-1, editor.CurrentIndex);
    }

    [Fact]
    public void TaskNamesAreStableAndScopedToAhgFolder()
    {
        var first = ScheduleIdentity.ProgramTask("program-id");
        Assert.Equal(first, ScheduleIdentity.ProgramTask("program-id"));
        Assert.NotEqual(first, ScheduleIdentity.ProgramTask("other-id"));
        Assert.StartsWith(@"AntiHeatGuard\AHG-Program-", first);
        Assert.Equal(@"AntiHeatGuard\AHG-DailyShutdown", ScheduleIdentity.ShutdownTask);
    }

    [Fact]
    public void CsvParserFindsOnlyTasksInsideAhgFolder()
    {
        var csv = "\"\\AntiHeatGuard\\AHG-Autostart\",\"13.12.2026 10:00:00\",\"Ready\"\r\n" +
                  "\"\\Microsoft\\OtherTask\",\"13.12.2026 10:00:00\",\"Ready\"\r\n" +
                  "\"\\AntiHeatGuard\\AHG-DailyShutdown\",\"13.12.2026 04:00:00\",\"Ready\"";
        var names = ScheduleIdentity.ParseTaskNames(csv);

        Assert.Equal([@"AntiHeatGuard\AHG-Autostart", @"AntiHeatGuard\AHG-DailyShutdown"], names);
    }

    [Fact]
    public void DailyTaskXmlContainsDescriptionTimeAndWorkingDirectory()
    {
        var path = @"C:\Tools & Apps\updater.exe";
        var xml = ScheduledTaskDefinition.Daily(ScheduleIdentity.ProgramTask("test"),
            path, "/quiet & now", "04:05", elevated: false);
        var document = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Contains("AHG", xml);
        Assert.Contains(AppContext.BaseDirectory, xml);
        Assert.Equal(path, document.Root!.Element(ns + "Actions")!.Element(ns + "Exec")!
            .Element(ns + "Command")!.Value);
        Assert.Equal(@"C:\Tools & Apps", document.Root.Element(ns + "Actions")!.Element(ns + "Exec")!
            .Element(ns + "WorkingDirectory")!.Value);
        Assert.Contains("T04:05:00", xml);
        Assert.Contains("LeastAvailable", xml);
        Assert.Equal("true", document.Descendants(ns + "StartWhenAvailable").Single().Value);
    }

    [Theory]
    [InlineData("04:00", 3, 59, "2026-12-31T04:00:00")]
    [InlineData("04:00", 4, 0, "2027-01-01T04:00:00")]
    [InlineData("04:00", 8, 16, "2027-01-01T04:00:00")]
    [InlineData("04:00", 9, 34, "2027-01-01T04:00:00")]
    [InlineData("00:00", 23, 59, "2027-01-01T00:00:00")]
    [InlineData("04:45", 4, 1, "2026-12-31T04:45:00")]
    public void DailyShutdownWarnsAtNextLocalTimeAndSkipsMissedRuns(
        string time, int hour, int minute, string expected)
    {
        Assert.True(ScheduleTime.TryParse(time, out var clock));
        var now = new DateTime(2026, 12, 31, hour, minute, 0, DateTimeKind.Local);
        var task = XDocument.Parse(ScheduledTaskDefinition.DailyShutdown(clock, now));
        XNamespace ns = task.Root!.Name.Namespace;
        string Value(string name) => task.Descendants(ns + name).Single().Value;

        Assert.Equal(expected, Value("StartBoundary"));
        Assert.Equal("1", Value("DaysInterval"));
        Assert.Equal("false", Value("StartWhenAvailable"));
        Assert.Equal("false", Value("WakeToRun"));
        Assert.Equal("InteractiveToken", Value("LogonType"));
        Assert.Equal(ScheduleService.ShutdownExecutable, Value("Command"));
        Assert.Equal("/s /f /t 60", Value("Arguments"));
    }

    [Fact]
    public void InvalidShutdownTimeCannotEnableDefaultShutdown()
    {
        var settings = new AppSettings();
        settings.Schedules.DailyShutdownEnabled = true;
        settings.Schedules.DailyShutdownTime = "25:00";
        SettingsNormalization.Apply(settings);
        Assert.False(settings.Schedules.DailyShutdownEnabled);
        Assert.Equal("04:00", settings.Schedules.DailyShutdownTime);
    }

    [Fact]
    public void NormalizationRejectsForeignTasksAndRepairsDuplicateProgramIds()
    {
        var settings = new AppSettings
        {
            Schedules = new ScheduleSettings
            {
                ManagedProgramTasks = [@"Microsoft\Windows\OtherTask", ScheduleIdentity.ProgramTask("one")],
                Programs =
                [
                    new ScheduledProgram { Id = "duplicate" },
                    new ScheduledProgram { Id = "duplicate" }
                ]
            }
        };

        SettingsNormalization.Apply(settings);

        Assert.Equal([ScheduleIdentity.ProgramTask("one")], settings.Schedules.ManagedProgramTasks);
        Assert.NotEqual(settings.Schedules.Programs[0].Id, settings.Schedules.Programs[1].Id);
    }

    [Fact]
    public void SchedulesSurviveJsonRoundTripAndNormalization()
    {
        var settings = new AppSettings
        {
            Schedules = new ScheduleSettings
            {
                DailyShutdownEnabled = true,
                DailyShutdownTime = "04:15",
                Programs = [new ScheduledProgram
                {
                    Name = "Update", Path = "update.exe", Arguments = "/quiet", Time = "bad"
                }]
            }
        };
        var restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        SettingsNormalization.Apply(restored);

        Assert.True(restored.Schedules.DailyShutdownEnabled);
        Assert.Equal("04:15", restored.Schedules.DailyShutdownTime);
        Assert.Equal("08:00", restored.Schedules.Programs[0].Time);
        Assert.Equal("/quiet", restored.Schedules.Programs[0].Arguments);
        Assert.NotEmpty(restored.Schedules.Programs[0].Id);
    }
}

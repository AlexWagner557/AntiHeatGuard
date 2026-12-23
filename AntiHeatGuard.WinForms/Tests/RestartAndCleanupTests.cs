using System.Text.Json;

namespace SysTempControl.Tests;

public sealed class RestartAndCleanupTests
{
    [Fact]
    public void SwitchingLanguageRefreshesFanNamesWithoutRenamingHardwareSensors()
    {
        var fan = new FanReading { Id = "msi-fan:1", Number = 1, ShortName = "Fan1", DisplayName = "Вентилятор 1" };
        var other = new FanReading { Id = "board", ShortName = "Fan2", DisplayName = "SYS_FAN2" };
        using var widget = new WidgetViewModel([fan, other]);
        foreach (var (language, name) in new[] { ("en", "Fan 1"), ("ru", "Вентилятор 1") })
        {
            var strings = Strings.Load(language);
            fan.Localize(strings);
            other.Localize(strings);
            Assert.Equal(name, widget.Rows[0].FullName);
            Assert.Equal("Fan1", widget.Rows[0].ShortName);
            Assert.Equal("SYS_FAN2", other.DisplayName);
            Assert.Equal(name, new WidgetItems([fan], []).Items.Single().Caption);
            var hardware = new HardwareViewModel([], [], [fan], strings);
            Assert.StartsWith(name + " — ", hardware.Sections.Last().Items.Single());
        }
    }

    [Fact]
    public async Task SettingsRoundTripThroughFreshStoreWithDifferentDiscoveryOrder()
    {
        var path = Path.GetTempFileName();
        try
        {
            var store = new SettingsStore(path);
            var settings = new AppSettings
            {
                Mode = "TrayAndWidget", Language = "en", WidgetStyle = "CompactVertical",
                WidgetLeft = -330, WidgetTop = 30, WidgetShadow = false, WidgetTopMost = false,
                ResourcesEnabled = true, ResourcesStyle = "CompactHorizontal", ResourcesLeft = 430, ResourcesTop = 95,
                TemperatureOrder = ["fan:1", "sensor:cpu"], ResourceOrder = ["net:a", "Cpu:CPU", "Memory:RAM"],
                DisabledSensorIds = ["cpu"], DisabledFanIds = ["2"], DisabledResourceIds = ["Cpu:CPU"],
                UiTransparency = false, UiAccentOnly = true, UiAccent = "#123456", LoggingEnabled = true,
                Power = new() { ShutdownAt = DateTime.Now.AddHours(3), OverheatProtection = true,
                    OverheatTemp = 97, OverheatSeconds = 120, KeepAwake = "M33", KeepAwakeUntil = DateTime.Now.AddMinutes(33) },
                Schedules = new() { DailyShutdownEnabled = true, DailyShutdownTime = "04:35",
                    Programs = [new() { Name = "test", Path = @"C:\Example.exe", Time = "15:31" }] }
            };
            SettingsNormalization.Apply(settings);
            settings.Profiles[0].EnterTemp = 65;
            settings.ActiveProfile = settings.Profiles[0].Name;
            store.QueueSave(settings);
            await store.FlushAsync();

            var loaded = await new SettingsStore(path).LoadAsync();
            Assert.Equal(JsonSerializer.Serialize(settings), JsonSerializer.Serialize(loaded));
            ResourceReading[] rows = [new(ResourceKind.Memory, "RAM", "RAM"), new(ResourceKind.Cpu, "CPU", "CPU"),
                new(ResourceKind.Network, "Eth02", "LAN", id: "net:a")];
            loaded.ApplyToResources(rows);
            using var widget = new WidgetViewModel(rows);
            widget.SetOrder(loaded.ResourceOrder);
            widget.SetLayout(loaded.ResourcesStyle);
            Assert.True(widget.IsHorizontal);
            Assert.Equal(["Eth02", "RAM"], widget.Rows.Select(row => row.ShortName));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task FlushReportsWriteFailureInsteadOfConfirmingUnsavedChanges()
    {
        var path = Path.GetTempFileName();
        try
        {
            var store = new SettingsStore(Path.Combine(path, "settings.json"));
            store.QueueSave(new AppSettings());
            await Assert.ThrowsAsync<IOException>(() => store.FlushAsync());
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ClearChecksActualTasksAndKeepsUnrelatedOnes(bool denied, bool stillPresent)
    {
        var program = ScheduleIdentity.ProgramTask("first");
        var orphan = ScheduleIdentity.ProgramTask("orphan");
        var unrelated = new[] { @"AntiHeatGuard\Personal", @"Other\AHG-Autostart", @"AntiHeatGuard\AHG-Program-wrong" };
        var names = new HashSet<string>(unrelated)
        {
            Autostart.TaskName, "SysTempControl", "AntiHeatGuard", ScheduleIdentity.ShutdownTask, program, orphan
        };
        var settings = new AppSettings
        {
            Schedules = new() { DailyShutdownEnabled = true, Programs = [new() { Id = "first" }],
                ManagedProgramTasks = [unrelated[0]] },
            Power = new() { ShutdownAt = DateTime.Now.AddMinutes(5), OverheatProtection = true }
        };
        int queries = 0;
        Task<ProcessResult> Run(IEnumerable<string> arguments, CancellationToken token)
        {
            var args = arguments.ToArray();
            if (args[0] == "/query")
            {
                queries++;
                return Task.FromResult(new ProcessResult(0, string.Join("\r\n", names.Select(n => $"\"\\{n}\",\"Ready\""))));
            }
            Assert.Equal("/delete", args[0]);
            string name = args[2];
            Assert.DoesNotContain(name, unrelated);
            if (name == orphan && denied) return Task.FromResult(new ProcessResult(1, "Access denied"));
            if (name != orphan || !stillPresent) names.Remove(name);
            return Task.FromResult(new ProcessResult(0, ""));
        }
        settings.CancelScheduledActions();
        var error = await ScheduledTaskCleanup.DeleteAsync(settings.Schedules, Run, default);
        Assert.Equal(2, queries);
        Assert.False(settings.Schedules.DailyShutdownEnabled);
        Assert.False(settings.Schedules.Programs.Single().Enabled);
        Assert.Null(settings.Power.ShutdownAt);
        Assert.True(settings.Power.OverheatProtection);
        Assert.True(unrelated.All(names.Contains));
        if (denied || stillPresent)
        {
            Assert.Contains(orphan, error);
            Assert.Contains(orphan, settings.Schedules.ManagedProgramTasks);
        }
        else
        {
            Assert.Null(error);
            Assert.Equal(unrelated.Length, names.Count);
            Assert.Empty(settings.Schedules.ManagedProgramTasks);
            Assert.Null(await ScheduledTaskCleanup.DeleteAsync(settings.Schedules, Run, default));
        }
    }
}

namespace SysTempControl;

/// <summary>
/// Компактное меню трея: только быстрые действия — датчики с температурами,
/// вентиляторы, выбор режима, открытие настроек и выход. Все настройки
/// живут в окне SettingsForm с вкладками.
/// </summary>
internal sealed class TrayMenu(Strings strings)
{
    private readonly Strings _strings = strings;

    internal ContextMenuStrip Build(
        IReadOnlyList<SensorReading> readings,
        IReadOnlyList<FanReading> fans,
        AppSettings settings,
        string appliedMode,
        TrayMenuCommands commands)
    {
        var menu = UiTheme.CreateMenu();
        AddSensors(menu, readings, commands.SelectSensor);
        AddFans(menu, fans, commands);
        AddFanModes(menu, settings, appliedMode, commands);
        AddPowerQuick(menu, settings.Power, commands);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_strings.T("menu.settings"), null, (_, _) => commands.ShowSettings());
        menu.Items.Add(_strings.T("menu.about"), null, (_, _) => commands.ShowAbout());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_strings.T("menu.exit"), null, (_, _) => commands.Exit());
        return menu;
    }

    private static void AddSensors(
        ContextMenuStrip menu, IReadOnlyList<SensorReading> readings, Action<SensorReading, bool> select)
    {
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var reading in readings)
        {
            var occurrence = labels.GetValueOrDefault(reading.DisplayName) + 1;
            labels[reading.DisplayName] = occurrence;
            var label = occurrence == 1 ? reading.DisplayName : $"{reading.DisplayName} ({occurrence})";
            if (reading.Temperature is not null)
                label = $"{label} — {reading.TemperatureText}";
            menu.Items.Add(Toggle(label, reading.Enabled, value => select(reading, value)));
        }
    }

    private void AddFans(ContextMenuStrip menu, IReadOnlyList<FanReading> fans, TrayMenuCommands commands)
    {
        if (fans.Count == 0) return;

        var parent = new ToolStripMenuItem(_strings.T("menu.fans"));
        foreach (var fan in fans)
            parent.DropDownItems.Add(Toggle(fan.DisplayName, fan.Enabled, value => commands.SelectFan(fan, value)));


        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(parent);
    }

    /// <summary>Динамические профили: отключённое усиление удерживает базовую скорость.</summary>
    private void AddFanModes(ContextMenuStrip menu, AppSettings settings,
        string appliedMode, TrayMenuCommands commands)
    {
        var choices = settings.Profiles.Select(profile =>
            (_strings.ModeName(profile.Name), profile.Name)).ToArray();
        if (choices.Length == 0) return;

        menu.Items.Add(Choices(_strings.T("menu.modeCurrent", _strings.ModeName(appliedMode)),
            appliedMode, commands.SelectFanMode, choices.ToArray()));
    }

    /// <summary>Быстрые действия питания: таймер выключения и бодрствование.</summary>
    private void AddPowerQuick(ContextMenuStrip menu, PowerSettings power, TrayMenuCommands commands)
    {
        menu.Items.Add(new ToolStripSeparator());

        var shutdownLabel = power.ShutdownAt is { } at
            ? _strings.T("power.shutdownAt", at.ToString("HH:mm"))
            : _strings.T("power.shutdown");
        var shutdown = new ToolStripMenuItem(shutdownLabel);
        (string Label, int Minutes)[] delays =
        [
            (_strings.T("power.minutes", 30), 30),
            (_strings.T("power.hours", 1), 60),
            (_strings.T("power.hours", 2), 120),
            (_strings.T("power.hours", 3), 180)
        ];
        foreach (var (label, minutes) in delays)
        {
            var item = new ToolStripMenuItem(label);
            item.Click += (_, _) => commands.SetShutdownTimer(minutes);
            shutdown.DropDownItems.Add(item);
        }
        var customShutdown = new ToolStripMenuItem(_strings.T("power.custom"));
        customShutdown.Click += (_, _) => commands.SetShutdownTimerCustom();
        shutdown.DropDownItems.Add(customShutdown);
        shutdown.DropDownItems.Add(new ToolStripSeparator());
        var cancelTimer = new ToolStripMenuItem(_strings.T("power.cancelTimer"))
        {
            Enabled = power.ShutdownAt is not null
        };
        cancelTimer.Click += (_, _) => commands.SetShutdownTimer(0);
        shutdown.DropDownItems.Add(cancelTimer);
        menu.Items.Add(shutdown);

        var keepAwake = Choices(_strings.T("power.keepAwake"), power.KeepAwake, commands.SetKeepAwake,
        [
            (_strings.T("power.keepDefault"), "Default"),
            (_strings.T("power.minutes", 30), "M30"),
            (_strings.T("power.hours", 1), "M60"),
            (_strings.T("power.hours", 2), "M120"),
            (_strings.T("power.indefinite"), "Indefinite")
        ]);
        var customAwakeMinutes = power.KeepAwake is ['M', .. var digits]
            && int.TryParse(digits, out var parsed) ? parsed : 0;
        var customAwake = new ToolStripMenuItem(customAwakeMinutes is > 0 and not 30 and not 60 and not 120
            ? $"{_strings.T("power.custom")} ({_strings.T("power.minutes", customAwakeMinutes)})"
            : _strings.T("power.custom"))
        {
            Checked = customAwakeMinutes is > 0 and not 30 and not 60 and not 120
        };
        customAwake.Click += (_, _) => commands.SetKeepAwakeCustom();
        keepAwake.DropDownItems.Add(customAwake);
        menu.Items.Add(keepAwake);
    }

    private static ToolStripMenuItem Toggle(string label, bool isChecked, Action<bool> change)
    {
        var item = new ToolStripMenuItem(label) { Checked = isChecked, CheckOnClick = true };
        item.CheckedChanged += (_, _) => change(item.Checked);
        return item;
    }

    private static ToolStripMenuItem Choices<T>(
        string label, T current, Action<T> select, (string Label, T Value)[] choices)
    {
        var parent = new ToolStripMenuItem(label);
        foreach (var (text, value) in choices)
        {
            var item = new ToolStripMenuItem(text) { Checked = EqualityComparer<T>.Default.Equals(current, value) };
            item.Click += (_, _) =>
            {
                foreach (ToolStripMenuItem sibling in parent.DropDownItems)
                    sibling.Checked = sibling == item;
                select(value);
            };
            parent.DropDownItems.Add(item);
        }

        return parent;
    }
}

internal sealed record TrayMenuCommands(
    Action<SensorReading, bool> SelectSensor,
    Action<FanReading, bool> SelectFan,
    Action<string> SelectFanMode,
    Action EditProfiles,
    Action EditGroups,
    Action<int> SetShutdownTimer,
    Action<string> SetKeepAwake,
    Action<bool> SetOverheat,
    Action<float> SetOverheatTemp,
    Action<int> SetOverheatSeconds,
    Action SetShutdownTimerCustom,
    Action SetKeepAwakeCustom,
    Action SetOverheatTempCustom,
    Action SetOverheatSecondsCustom,
    Action<DisplayMode> SelectMode,
    Action<string> SelectStyle,
    Action<bool> SetTopMost,
    Action<bool> SetLogging,
    Action<string> SelectLanguage,
    Action ShowSettings,
    Action ShowAbout,
    Action ExportSettings,
    Action ImportSettings,
    Action ResetSettings,
    Action<bool> SetTransparency,
    Action<string> SetAccentTint,
    Action Exit);

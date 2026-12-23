namespace SysTempControl;

/// <summary>
/// Дополняет загруженные настройки недостающими полями и дефолтами.
/// Общая точка для файла настроек и импорта профиля.
/// </summary>
internal static class SettingsNormalization
{
    private static List<string> CleanIds(List<string>? ids) =>
        (ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();

    internal static void Apply(AppSettings settings)
    {
        settings.Mode ??= "Tray";
        settings.WidgetStyle ??= "Full";
        if (settings.ResourcesStyle is not ("CompactH" or "CompactV" or "CompactHorizontal" or "CompactVertical"))
            settings.ResourcesStyle = "Full";
        settings.Language ??= Strings.DefaultCode;
        settings.UiAccent ??= "";
        settings.DisabledSensorIds ??= [];
        settings.DisabledFanIds ??= [];
        settings.TemperatureOrder = CleanIds(settings.TemperatureOrder);
        settings.ResourceOrder = CleanIds(settings.ResourceOrder);
        settings.DisabledResourceIds = CleanIds(settings.DisabledResourceIds);
        settings.FanRules ??= [];
        if (settings.Profiles is null || settings.Profiles.Count == 0)
            settings.Profiles = ProfileLibrary.Defaults();
        foreach (var profile in settings.Profiles)
            profile.EasingCurve = EasingFunctions.Normalize(profile.EasingCurve);
        settings.ActiveProfile ??= ProfileLibrary.Optimal;
        settings.ProfileGroups ??= [];
        if (settings.StaticPresets is null || settings.StaticPresets.Count == 0)
            settings.StaticPresets = StaticLibrary.Defaults();
        settings.ActiveStaticPreset ??= "";
        settings.Power ??= new PowerSettings();
        settings.Schedules ??= new ScheduleSettings();
        if (!ScheduleTime.TryParse(settings.Schedules.DailyShutdownTime, out _))
        {
            settings.Schedules.DailyShutdownEnabled = false;
            settings.Schedules.DailyShutdownTime = "04:00";
        }
        settings.Schedules.Programs ??= [];
        settings.Schedules.ManagedProgramTasks = (settings.Schedules.ManagedProgramTasks ?? [])
            .Where(ScheduleIdentity.IsManagedProgramTask)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var scheduleIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var program in settings.Schedules.Programs)
        {
            if (string.IsNullOrWhiteSpace(program.Id) || !scheduleIds.Add(program.Id))
                program.Id = Guid.NewGuid().ToString("N");
            program.Name ??= "";
            program.Path ??= "";
            program.Arguments ??= "";
            program.Time = ScheduleTime.Normalize(program.Time, "08:00");
        }

        // В старом списке включённых датчиков могли отсутствовать недоступные без прав датчики.
        if (settings.EnabledSensorIds is not null)
        {
            settings.EnabledSensorIds = null;
            settings.DisabledSensorIds = [];
        }
    }
}

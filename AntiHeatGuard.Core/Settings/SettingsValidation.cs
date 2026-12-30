namespace SysTempControl;

/// <summary>Проверяет снимок до миграции, применения к оборудованию и синхронизации с Windows.</summary>
internal static class SettingsValidation
{
    internal static void Validate(AppSettings settings)
    {
        if (settings.Power is { } power)
        {
            if (power.OverheatTemp is not (>= 50 and <= 115) || power.OverheatSeconds is < 60 or > 3600)
                throw new InvalidDataException("Проверьте порог выключения (50–115 °C) и задержку (60–3600 с).");
            if (power.KeepAwake is not ("Default" or "Indefinite") &&
                (power.KeepAwake is not ['M', .. var value] || !int.TryParse(value, out var minutes)
                    || minutes is < 1 or > 1440 || power.KeepAwakeUntil is null))
                throw new InvalidDataException("Недопустимый режим бодрствования.");
        }

        ValidateCooling(settings);
        if (settings.Schedules is { } schedule) ValidateSchedules(schedule);
    }

    private static void ValidateCooling(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ActiveProfile))
            throw new InvalidDataException("Не указано имя активного профиля.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in settings.Profiles ?? [])
        {
            if (profile is null || string.IsNullOrWhiteSpace(profile.Name) || !names.Add(profile.Name.Trim()))
                throw new InvalidDataException("У каждого профиля охлаждения должно быть уникальное имя.");
            if (profile.EnterTemp is not (>= 30 and <= 95) || profile.FullSpeedTemp is not (>= 45 and <= 110)
                || profile.EnterTemp >= profile.FullSpeedTemp)
                throw new InvalidDataException($"Профиль «{profile.Name}»: проверьте пороги EnterTemp и FullSpeedTemp.");
            if (!IsPercent(profile.BaselinePercent) || !IsPercent(profile.MinPercent)
                || profile.MaxPercent is not (>= 10 and <= 100)
                || profile.BaselinePercent > profile.MinPercent || profile.MinPercent > profile.MaxPercent)
                throw new InvalidDataException($"Профиль «{profile.Name}»: требуется 0 ≤ BaselinePercent ≤ MinPercent ≤ MaxPercent ≤ 100, MaxPercent ≥ 10.");
            if (profile.ArmSeconds is < 0 or > 120 || profile.DropConfirmSeconds is < 0 or > 120
                || profile.ReleaseSeconds is < 0 or > 600 || profile.RampUpSeconds is < 0 or > 600
                || profile.RampDownSeconds is < 0 or > 600)
                throw new InvalidDataException($"Профиль «{profile.Name}»: проверьте задержки включения, снижения и разгона.");
        }

        // Числовые параметры правил пересчитываются по активному профилю при инициализации.
        if (settings.FanRules?.Any(rule => rule is null || string.IsNullOrWhiteSpace(rule.FanId)
                || string.IsNullOrWhiteSpace(rule.SensorId)) == true)
            throw new InvalidDataException("В правиле охлаждения не указан вентилятор или датчик.");
        if (settings.StaticPresets?.Any(preset => preset is null || !IsPercent(preset.DefaultPercent)
                || preset.PerFan?.Values.Any(speed => !IsPercent(speed)) == true) == true)
            throw new InvalidDataException("Недопустимая скорость вентилятора.");

        if (settings.ProfileGroups?.Any(group => group is null || group.Programs?.Any(name => name is null) == true) == true)
            throw new InvalidDataException("Некорректная запись в группе программ.");
    }

    // Проверяем ссылки после подстановки встроенных профилей для файлов предыдущих версий.
    internal static void ValidateReferences(AppSettings settings, bool hasActiveProfile)
    {
        if (ProfileLibrary.Find(settings.Profiles, settings.ActiveProfile) is null)
        {
            if (hasActiveProfile)
                throw new InvalidDataException($"Активный профиль «{settings.ActiveProfile}» не найден.");
            settings.ActiveProfile = settings.Profiles[0].Name;
        }

        foreach (var group in settings.ProfileGroups)
            if (ProfileLibrary.Find(settings.Profiles, group.ProfileName) is null)
                throw new InvalidDataException($"Группа «{group.Name}» ссылается на отсутствующий профиль.");
    }

    private static bool IsPercent(float value) => value is >= 0 and <= 100;

    private static void ValidateSchedules(ScheduleSettings schedule)
    {
        if (schedule.DailyShutdownEnabled && !ScheduleTime.TryParse(schedule.DailyShutdownTime, out _))
            throw new InvalidDataException("Недопустимое время ежедневного выключения.");
        foreach (var program in schedule.Programs ?? [])
        {
            if (program is null || string.IsNullOrWhiteSpace(program.Path) ||
                program.Path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !ScheduleTime.TryParse(program.Time, out _))
                throw new InvalidDataException("Проверьте путь и время запуска программы в расписании.");
        }
    }
}

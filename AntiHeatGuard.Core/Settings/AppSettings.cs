namespace SysTempControl;

/// <summary>Настройки отображения и список выключенных датчиков.</summary>
public sealed class AppSettings
{
    public List<string> DisabledSensorIds { get; set; } = new();
    public List<string>? EnabledSensorIds { get; set; }
    public List<string> TemperatureOrder { get; set; } = [];
    public List<string> ResourceOrder { get; set; } = [];
    public List<string> DisabledResourceIds { get; set; } = [];
    public string Mode { get; set; } = "Tray";
    public bool RestoreWidgetOnly { get; set; }

    internal void SetTemperatureWidget(bool enabled)
    {
        if (enabled == (Mode != "Tray")) return;
        if (!enabled) RestoreWidgetOnly = Mode == "Widget";
        Mode = !enabled ? "Tray" : RestoreWidgetOnly ? "Widget" : "TrayAndWidget";
    }

    public int WidgetLeft { get; set; } = -1;
    public int WidgetTop { get; set; } = -1;
    public bool WidgetTopMost { get; set; } = true;
    public bool WidgetShadow { get; set; } = true;
    public string WidgetStyle { get; set; } = "Full";
    public bool ResourcesEnabled { get; set; }
    public string ResourcesStyle { get; set; } = "Full";
    public int ResourcesLeft { get; set; } = -1;
    public int ResourcesTop { get; set; } = -1;
    public bool LoggingEnabled { get; set; }
    public string Language { get; set; } = "ru";
    public List<string> DisabledFanIds { get; set; } = new();
    public List<FanRule> FanRules { get; set; } = new();
    public List<CoolingProfile> Profiles { get; set; } = new();
    public string ActiveProfile { get; set; } = ProfileLibrary.Optimal;
    public List<ProfileGroup> ProfileGroups { get; set; } = new();
    public List<StaticPreset> StaticPresets { get; set; } = new();
    public string ActiveStaticPreset { get; set; } = "";
    public PowerSettings Power { get; set; } = new();
    public ScheduleSettings Schedules { get; set; } = new();

    /// <summary>Полупрозрачный акриловый фон окон; false — сплошной цвет темы.</summary>
    public bool UiTransparency { get; set; } = true;

    /// <summary>Цвет акцента акрила (#RRGGBB); пусто — акцент из темы.</summary>
    public string UiAccent { get; set; } = "";

    /// <summary>Сохранять акцентный акрил активным даже при потере окном фокуса.</summary>
    public bool UiAccentOnly { get; set; }

    /// <summary>Копирует все настройки из другого объекта (сброс и импорт профиля).</summary>
    public void CopyFrom(AppSettings source)
    {
        DisabledSensorIds = source.DisabledSensorIds;
        EnabledSensorIds = source.EnabledSensorIds;
        TemperatureOrder = source.TemperatureOrder;
        ResourceOrder = source.ResourceOrder;
        DisabledResourceIds = source.DisabledResourceIds;
        Mode = source.Mode;
        RestoreWidgetOnly = source.RestoreWidgetOnly;
        WidgetLeft = source.WidgetLeft;
        WidgetTop = source.WidgetTop;
        WidgetTopMost = source.WidgetTopMost;
        WidgetShadow = source.WidgetShadow;
        WidgetStyle = source.WidgetStyle;
        ResourcesEnabled = source.ResourcesEnabled;
        ResourcesStyle = source.ResourcesStyle;
        ResourcesLeft = source.ResourcesLeft;
        ResourcesTop = source.ResourcesTop;
        LoggingEnabled = source.LoggingEnabled;
        Language = source.Language;
        DisabledFanIds = source.DisabledFanIds;
        FanRules = source.FanRules;
        Profiles = source.Profiles;
        ActiveProfile = source.ActiveProfile;
        ProfileGroups = source.ProfileGroups;
        StaticPresets = source.StaticPresets;
        ActiveStaticPreset = source.ActiveStaticPreset;
        Power = source.Power;
        Schedules = source.Schedules;
        UiTransparency = source.UiTransparency;
        UiAccent = source.UiAccent;
        UiAccentOnly = source.UiAccentOnly;
    }

    internal void CancelScheduledActions()
    {
        Schedules.DisableAll();
        Power.ShutdownAt = null;
    }

    internal void ApplyToResources(IEnumerable<ResourceReading> rows)
    {
        foreach (var row in rows)
            row.Enabled = !DisabledResourceIds.Contains(row.Id);
    }

    internal void SetResourceEnabled(ResourceReading row, bool enabled)
    {
        if (enabled) DisabledResourceIds.Remove(row.Id);
        else if (!DisabledResourceIds.Contains(row.Id)) DisabledResourceIds.Add(row.Id);
        row.Enabled = enabled;
    }

    public void ApplyTo(IEnumerable<SensorReading> readings)
    {
        var disabled = new HashSet<string>(DisabledSensorIds ?? [], StringComparer.Ordinal);
        foreach (var reading in readings)
        {
            reading.Enabled = !disabled.Contains(reading.Id)
                && (reading.LegacyId is null || !disabled.Contains(reading.LegacyId));
        }
    }

    public void CaptureFrom(IEnumerable<SensorReading> readings)
    {
        var current = readings.ToArray();
        var knownIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reading in current)
        {
            knownIds.Add(reading.Id);
            if (reading.LegacyId is { } legacyId)
                knownIds.Add(legacyId);
        }

        // Настройки временно отсутствующих датчиков пригодятся при следующем запуске.
        DisabledSensorIds = (DisabledSensorIds ?? []).Where(id => !knownIds.Contains(id))
            .Concat(current.Where(reading => !reading.Enabled).Select(reading => reading.Id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public void ApplyToFans(IEnumerable<FanReading> fans)
    {
        var disabled = new HashSet<string>(DisabledFanIds ?? [], StringComparer.Ordinal);
        foreach (var fan in fans)
            fan.Enabled = !disabled.Contains(fan.Id);
    }

    public void CaptureFromFans(IEnumerable<FanReading> fans)
    {
        var current = fans.ToArray();
        var knownIds = new HashSet<string>(current.Select(fan => fan.Id), StringComparer.Ordinal);
        DisabledFanIds = (DisabledFanIds ?? []).Where(id => !knownIds.Contains(id))
            .Concat(current.Where(fan => !fan.Enabled).Select(fan => fan.Id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}

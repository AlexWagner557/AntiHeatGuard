using System.Text;
using System.Text.Json;

namespace SysTempControl;

/// <summary>Экспорт и проверка импортируемых настроек без зависимости от UI-хоста.</summary>
internal static class SettingsTransfer
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly UTF8Encoding Utf8 = new(false);

    internal static Task ExportAsync(AppSettings settings, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (string.Equals(Path.GetFullPath(path), SettingsStore.DefaultPath, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Для экспорта выберите другой файл. Этот файл используется приложением.");
        return File.WriteAllTextAsync(path, JsonSerializer.Serialize(settings, JsonOptions), Utf8);
    }

    internal static async Task<AppSettings> ImportAsync(string path) =>
        (await ReadAsync(path, importing: true).ConfigureAwait(false)).Settings;

    internal static async Task<(AppSettings Settings, bool Migrated)> ReadAsync(string path, bool importing = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = await File.ReadAllTextAsync(path, new UTF8Encoding(false, true)).ConfigureAwait(false);
        using var document = JsonSerializer.Deserialize<JsonDocument>(json)
            ?? throw new InvalidDataException("Файл настроек пуст.");
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !JsonSerializerOptions.Default.GetTypeInfo(typeof(AppSettings)).Properties.Any(property =>
                root.TryGetProperty(property.Name, out var value) && value.ValueKind != JsonValueKind.Null))
            throw new InvalidDataException("Файл не содержит настроек Anti Heat Guard.");

        // Одиночные общие поля вроде Language и Mode встречаются в файлах других программ.
        if (importing && !root.EnumerateObject().Any(IsProfileData))
            throw new InvalidDataException("Выберите файл настроек, экспортированный из Anti Heat Guard.");

        var settings = root.Deserialize<AppSettings>() ?? throw new InvalidDataException("Файл настроек пуст.");
        var migrated = settings.EnabledSensorIds is not null;
        SettingsValidation.Validate(settings);
        SettingsNormalization.Apply(settings);
        SettingsValidation.ValidateReferences(settings, root.TryGetProperty(nameof(AppSettings.ActiveProfile), out _));
        return (settings, migrated);
    }

    private static bool IsProfileData(JsonProperty property) => property.Name switch
    {
        nameof(AppSettings.DisabledSensorIds) or nameof(AppSettings.EnabledSensorIds)
            or nameof(AppSettings.FanRules) or nameof(AppSettings.Profiles)
            or nameof(AppSettings.ProfileGroups) or nameof(AppSettings.TemperatureOrder)
            or nameof(AppSettings.ResourceOrder) or nameof(AppSettings.DisabledResourceIds)
            => property.Value.ValueKind == JsonValueKind.Array,
        nameof(AppSettings.Power) => property.Value.ValueKind == JsonValueKind.Object
            && property.Value.TryGetProperty(nameof(PowerSettings.OverheatSeconds), out _),
        nameof(AppSettings.Schedules) => property.Value.ValueKind == JsonValueKind.Object
            && property.Value.TryGetProperty(nameof(ScheduleSettings.DailyShutdownTime), out _),
        _ => false
    };
}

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
        return File.WriteAllTextAsync(path, JsonSerializer.Serialize(settings, JsonOptions), Utf8);
    }

    internal static async Task<AppSettings> ImportAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var imported = JsonSerializer.Deserialize<AppSettings>(
            await File.ReadAllTextAsync(path, Utf8).ConfigureAwait(false))
            ?? throw new InvalidDataException("Файл настроек пуст");
        SettingsNormalization.Apply(imported);
        return imported;
    }
}

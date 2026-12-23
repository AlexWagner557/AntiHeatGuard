using System.Diagnostics;
using System.Text.Json;

namespace SysTempControl;

internal interface ISettingsStore
{
    Task<AppSettings> LoadAsync();
    void QueueSave(AppSettings settings);
    Task FlushAsync();
}

internal sealed class SettingsStore(string path) : ISettingsStore
{
    internal static SettingsStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SysTempControl", "settings.json"));

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _gate = new();
    private string? _pending;
    private bool _writing;
    private Task<bool> _writer = Task.FromResult(true);

    public async Task<AppSettings> LoadAsync()
    {
        AppSettings settings;
        try
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            settings = new AppSettings();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Trace.TraceWarning("Настройки не прочитаны: {0}", error.Message);
            settings = new AppSettings();
        }

        var migrated = settings.EnabledSensorIds is not null;
        SettingsNormalization.Apply(settings);
        if (migrated)
            await WriteAsync(JsonSerializer.Serialize(settings, JsonOptions)).ConfigureAwait(false);

        return settings;
    }

    public void QueueSave(AppSettings settings)
    {
        // Снимаем копию на UI-потоке: пользователь может изменить Settings до начала записи.
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        lock (_gate)
        {
            _pending = json;
            if (_writing) return;
            _writing = true;
            _writer = Task.Run(WritePendingAsync);
        }
    }

    public async Task FlushAsync()
    {
        Task<bool> writer;
        lock (_gate) writer = _writer;
        if (!await writer.ConfigureAwait(false)) throw new IOException($"Could not save settings: {path}");
    }

    private async Task<bool> WritePendingAsync()
    {
        bool saved = true;
        while (true)
        {
            string json;
            lock (_gate)
            {
                if (_pending is null)
                {
                    _writing = false;
                    return saved;
                }

                json = _pending;
                _pending = null;
            }
            saved = await WriteAsync(json).ConfigureAwait(false);
        }
    }

    internal async Task<bool> WriteAsync(string json, Action<string, string>? replace = null)
    {
        var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            await File.WriteAllTextAsync(tempPath, json).ConfigureAwait(false);
            if (replace is null)
                File.Move(tempPath, path, overwrite: true);
            else
                replace(tempPath, path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Настройки не сохранены: {0}", error.Message);
            return false;
        }
        finally
        {
            try { File.Delete(tempPath); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Временный файл настроек не удалён: {0}", error.Message);
            }
        }
    }
}

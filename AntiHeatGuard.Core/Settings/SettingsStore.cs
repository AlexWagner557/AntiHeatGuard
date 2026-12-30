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
    internal static readonly string DefaultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SysTempControl", "settings.json");

    internal static SettingsStore Default { get; } = new(DefaultPath);

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _gate = new();
    private string? _pending;
    private bool _writing;
    private Task<bool> _writer = Task.FromResult(true);

    internal string? ReadError { get; private set; }

    public async Task<AppSettings> LoadAsync()
    {
        try
        {
            var (settings, migrated) = await SettingsTransfer.ReadAsync(path).ConfigureAwait(false);
            ReadError = null;
            if (migrated && !await WriteAsync(JsonSerializer.Serialize(settings, JsonOptions),
                    (temp, target) => File.Replace(temp, target, BackupPath())).ConfigureAwait(false))
                throw new IOException($"Не удалось сохранить копию и обновить настройки: {path}");
            return settings;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            ReadError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
                                      or InvalidDataException or System.Text.DecoderFallbackException)
        {
            ReadError = error.Message;
            Trace.TraceWarning("Настройки не прочитаны: {0}", ReadError);
        }

        // При ошибке чтения это временный профиль. Автосохранение заблокировано до явного восстановления.
        var defaults = new AppSettings();
        SettingsNormalization.Apply(defaults);
        return defaults;
    }

    private string BackupPath() => $"{path}.{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.bak";

    internal async Task RecoverAsync()
    {
        if (ReadError is null) return;
        var backup = BackupPath();
        try
        {
            await Task.Run(() => File.Copy(path, backup)).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            // Пользователь уже убрал исходный файл.
        }
        ReadError = null;
    }

    public void QueueSave(AppSettings settings)
    {
        if (ReadError is not null) return;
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
        if (ReadError is not null) throw new IOException(ReadError);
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

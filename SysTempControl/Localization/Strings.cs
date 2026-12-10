using System.Text.Json;
using System.Text.Encodings.Web;

namespace SysTempControl;

/// <summary>
/// Локализация интерфейса из JSON-файлов в папке lang рядом с программой.
/// При первом запуске создаются lang\ru.json и lang\en.json со встроенными
/// текстами — их можно править или добавлять свои языки без пересборки.
/// Порядок фолбэка: файл языка → встроенный словарь языка → русский встроенный.
/// </summary>
internal sealed class Strings
{
    internal const string DefaultCode = "ru";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Читабельная кириллица: файлы правятся людьми.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private readonly Dictionary<string, string> _map;

    internal string Code { get; }

    private Strings(string code, Dictionary<string, string> map)
    {
        Code = code;
        _map = map;
    }

    internal string T(string key) =>
        _map.TryGetValue(key, out var value) ? value
        : BuiltInStrings.Russian.TryGetValue(key, out var fallback) ? fallback : key;

    internal string T(string key, params object[] args) => string.Format(T(key), args);

    /// <summary>Локализует имя встроенного режима или пресета; пользовательские имена — как есть.</summary>
    internal string ModeName(string name) => name switch
    {
        ProfileLibrary.Moderate => T("profile.moderate"),
        ProfileLibrary.Optimal => T("profile.optimal"),
        ProfileLibrary.Aggressive => T("profile.aggressive"),
        StaticLibrary.Quiet => T("static.quiet"),
        StaticLibrary.Medium => T("static.medium"),
        StaticLibrary.Loud => T("static.loud"),
        StaticLibrary.Max => T("static.max"),
        _ => name
    };

    internal static string DirectoryPath => Path.Combine(AppContext.BaseDirectory, "lang");

    /// <summary>
    /// Загружает язык: встроенный словарь этого языка поверх русского,
    /// затем файл lang\код.json поверх всего.
    /// </summary>
    internal static Strings Load(string code, Action<string>? log = null)
    {
        var map = new Dictionary<string, string>(BuiltInStrings.Russian, StringComparer.Ordinal);
        if (BuiltInStrings.For(code) is { } builtin && code != DefaultCode)
            foreach (var pair in builtin)
                map[pair.Key] = pair.Value;

        var path = Path.Combine(DirectoryPath, code + ".json");
        try
        {
            if (File.Exists(path) && ReadFile(path, log) is { } file)
                foreach (var pair in file)
                    map[pair.Key] = pair.Value;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Языковой файл {code}.json не прочитан: {error.Message}");
        }

        return new Strings(code, map);
    }

    /// <summary>Пишет lang\ru.json и lang\en.json со встроенными текстами, если их нет.</summary>
    internal static void EnsureDefaultFiles(Action<string>? log = null)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            WriteDefault("ru", BuiltInStrings.Russian, log);
            WriteDefault("en", BuiltInStrings.English, log);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Языковые файлы не созданы: {error.Message}");
        }
    }

    private static void WriteDefault(string code, Dictionary<string, string> map, Action<string>? log)
    {
        var path = Path.Combine(DirectoryPath, code + ".json");
        if (File.Exists(path)) return;
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(map, JsonOptions));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            log?.Invoke($"Языковой файл {code}.json не создан: {error.Message}");
        }
    }

    /// <summary>Доступные языки: ru и en всегда, плюс прочие файлы в папке lang.</summary>
    internal static IReadOnlyList<(string Code, string Name)> Available(Action<string>? log = null)
    {
        var list = new List<(string, string)>
        {
            ("ru", BuiltInStrings.Russian["language.name"]),
            ("en", BuiltInStrings.English["language.name"])
        };
        try
        {
            foreach (var file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
            {
                var code = Path.GetFileNameWithoutExtension(file);
                if (code.Length == 0 || list.Any(entry => entry.Item1 == code)) continue;

                string name;
                try
                {
                    name = ReadFile(file, log) is { } map
                        && map.TryGetValue("language.name", out var value)
                        ? value : code;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    name = code;
                }
                list.Add((code, name));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        return list;
    }

    private static Dictionary<string, string>? ReadFile(string path, Action<string>? log)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
        }
        catch (JsonException error)
        {
            log?.Invoke($"Языковой файл {Path.GetFileName(path)} повреждён: {error.Message}");
            return null;
        }
    }
}

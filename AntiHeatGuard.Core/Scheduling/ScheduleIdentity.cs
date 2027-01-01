using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace SysTempControl;

internal static class ScheduleIdentity
{
    internal const string Folder = "AntiHeatGuard";
    internal const string ShutdownTask = Folder + @"\AHG-DailyShutdown";

    private static readonly string[] ApplicationNames =
        ["AntiHeatGuard.WinUI.exe", "AntiHeatGuard.WinForms.exe", "AntiHeatGuard.exe", "SysTempControl.exe"];

    internal static string? CurrentExecutable =>
        Environment.ProcessPath is { } path && IsApplication(path) ? path : null;

    internal static bool IsApplication(string path) =>
        Path.IsPathFullyQualified(path) && ApplicationNames.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);

    // Вызывается в фоне только при смене пути. Не подменяем второй интерфейс или более новую копию.
    internal static bool CanReplace(string previous, string current)
    {
        if (!IsApplication(previous)) return false;
        if (previous.Equals(current, StringComparison.OrdinalIgnoreCase)) return true;
        var name = Path.GetFileName(previous);
        if (!name.Equals(Path.GetFileName(current), StringComparison.OrdinalIgnoreCase)
            && !name.Equals("AntiHeatGuard.exe", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("SysTempControl.exe", StringComparison.OrdinalIgnoreCase)) return false;

        // Не обращаемся к сетевым папкам из импортированного профиля.
        if (previous.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        try
        {
            var file = FileVersionInfo.GetVersionInfo(previous);
            if (file.ProductName?.StartsWith("Anti Heat Guard", StringComparison.OrdinalIgnoreCase) != true
                && !string.Equals(file.ProductName, "SysTempControl", StringComparison.OrdinalIgnoreCase)) return false;

            var version = new Version(file.FileMajorPart, file.FileMinorPart, file.FileBuildPart, file.FilePrivatePart);
            return version <= typeof(ScheduleIdentity).Assembly.GetName().Version;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true; // Папка предыдущей версии уже удалена.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    internal static string ProgramTask(string id)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)))[..16];
        return $@"{Folder}\AHG-Program-{hash}";
    }

    internal static bool IsManagedProgramTask(string? name)
    {
        const string prefix = Folder + @"\AHG-Program-";
        return name is not null && name.Length == prefix.Length + 16
            && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && name.AsSpan(prefix.Length).IndexOfAnyExcept("0123456789ABCDEFabcdef") < 0;
    }

    private static bool IsOwned(string name) =>
        IsManagedProgramTask(name) || name.Equals(ShutdownTask, StringComparison.OrdinalIgnoreCase)
        || Autostart.TaskNames.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Первое поле CSV не зависит от языка Планировщика заданий.</summary>
    internal static IReadOnlyList<string> ParseTaskNames(string csv)
    {
        var names = new List<string>();
        foreach (var rawLine in csv.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length < 2 || line[0] != '"') continue;
            var end = line.IndexOf('"', 1);
            if (end < 0) continue;
            var name = line[1..end].Replace("\"\"", "\"");
            name = name.TrimStart('\\');
            if (IsOwned(name)) names.Add(name);
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

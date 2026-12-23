using System.Security.Cryptography;
using System.Text;

namespace SysTempControl;

internal static class ScheduleIdentity
{
    internal const string Folder = "AntiHeatGuard";
    internal const string ShutdownTask = Folder + @"\AHG-DailyShutdown";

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

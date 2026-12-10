using System.Diagnostics;

namespace SysTempControl;

/// <summary>
/// Следит за списком запущенных процессов и сообщает, какой режим охлаждения
/// выбран группами программ. Совпадение пересчитывается периодически и сразу
/// после изменения списка групп.
/// </summary>
internal sealed class GroupProfileMonitor(Action<string> log) : IDisposable
{
    private readonly object _gate = new();
    private IReadOnlyList<ProfileGroup> _groups = [];
    private System.Threading.Timer? _timer;
    private string? _match;

    /// <summary>Срабатывает, когда совпадение сменилось (появилось, изменилось или пропало).</summary>
    internal event Action? MatchChanged;

    /// <summary>Профиль первой совпавшей группы либо null, если ничего не запущено.</summary>
    internal string? CurrentMatch
    {
        get
        {
            lock (_gate) return _match;
        }
    }

    internal void Configure(IReadOnlyList<ProfileGroup> groups)
    {
        lock (_gate) _groups = groups;
        _ = Task.Run(Evaluate);
    }

    internal void StartPolling(int intervalMs) =>
        _timer = new System.Threading.Timer(_ => Evaluate(), null, intervalMs, intervalMs);

    public void Dispose() => _timer?.Dispose();

    private void Evaluate()
    {
        IReadOnlyList<ProfileGroup> groups;
        lock (_gate) groups = _groups;

        string? match = null;
        try
        {
            if (groups.Count > 0)
                match = Match(groups, RunningProcessNames());
        }
        catch (Exception error)
        {
            log($"Список процессов недоступен: {error.Message}");
        }

        var changed = false;
        lock (_gate)
        {
            if (_match != match)
            {
                _match = match;
                changed = true;
            }
        }
        if (changed)
            MatchChanged?.Invoke();
    }

    /// <summary>
    /// Чистая проверка: возвращает профиль первой группы, у которой запущена
    /// хотя бы одна программа. Группы без привязки или без программ пропускаются.
    /// </summary>
    internal static string? Match(IReadOnlyList<ProfileGroup> groups, ISet<string> processes)
    {
        foreach (var group in groups)
        {
            if (group.ProfileName is not { Length: > 0 }) continue;
            if (group.Programs is not { Count: > 0 }) continue;
            if (group.Programs.Any(entry => ProgramMatches(entry, processes)))
                return group.ProfileName;
        }
        return null;
    }

    /// <summary>Совпадение по имени процесса: «game.exe», «game» и путь к файлу равнозначны.</summary>
    internal static bool ProgramMatches(string entry, ISet<string> processes)
    {
        var name = Path.GetFileName(entry.Trim());
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        return name.Length > 0 && processes.Contains(name);
    }

    private static HashSet<string> RunningProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            try { names.Add(process.ProcessName); }
            catch (InvalidOperationException) { }
            process.Dispose();
        }
        return names;
    }
}

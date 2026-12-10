using System.Diagnostics;
using System.Threading.Channels;

namespace SysTempControl;

/// <summary>
/// Следит за списком запущенных процессов и сообщает, какой режим охлаждения
/// выбран группами программ. Все пересчёты выполняет один последовательный worker.
/// </summary>
internal sealed class GroupProfileMonitor : IDisposable
{
    private readonly object _gate = new();
    private readonly Action<string> _log;
    private readonly Func<ISet<string>> _processNames;
    private readonly Channel<bool> _requests = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
    private readonly Task _worker;
    private IReadOnlyList<ProfileGroup> _groups = [];
    private System.Threading.Timer? _timer;
    private string? _match;

    internal GroupProfileMonitor(Action<string> log, Func<ISet<string>>? processNames = null)
    {
        _log = log;
        _processNames = processNames ?? RunningProcessNames;
        _worker = RunAsync();
    }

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
        RequestEvaluation();
    }

    internal void StartPolling(int intervalMs) =>
        _timer = new System.Threading.Timer(_ => RequestEvaluation(), null, intervalMs, intervalMs);

    /// <summary>Прекращает новые запросы и ждёт завершения уже начатого сканирования.</summary>
    internal Task StopAsync()
    {
        Dispose();
        return _worker;
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _requests.Writer.TryComplete();
    }

    private void RequestEvaluation() => _requests.Writer.TryWrite(true);

    private async Task RunAsync()
    {
        // Даже первый запрос не выполняет сканирование процессов на потоке вызывающего.
        await Task.Yield();
        await foreach (var _ in _requests.Reader.ReadAllAsync().ConfigureAwait(false))
            Evaluate();
    }

    private void Evaluate()
    {
        IReadOnlyList<ProfileGroup> groups;
        lock (_gate) groups = _groups;

        string? match = null;
        try
        {
            if (groups.Count > 0)
                match = Match(groups, _processNames());
        }
        catch (Exception error)
        {
            _log($"Список процессов недоступен: {error.Message}");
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

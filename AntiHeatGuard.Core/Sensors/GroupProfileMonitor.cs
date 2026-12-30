using System.Threading.Channels;

namespace SysTempControl;

/// <summary>
/// Следит за списком запущенных процессов и сообщает, какой режим охлаждения
/// выбран группами программ. Все пересчёты выполняет один последовательный worker.
/// </summary>
internal interface IGroupProfileMonitor : IDisposable
{
    event Action? MatchChanged;
    string? CurrentMatch { get; }
    void Configure(IReadOnlyList<ProfileGroup> groups);
    void StartPolling(int intervalMs);
    Task StopAsync();
}

internal sealed class GroupProfileMonitor : IGroupProfileMonitor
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

    public GroupProfileMonitor(IDiagnosticLog log) : this(log.Write, null) { }

    internal GroupProfileMonitor(Action<string> log, Func<ISet<string>>? processNames = null)
    {
        _log = log;
        _processNames = processNames ?? RunningPrograms.Names;
        _worker = Task.Run(RunAsync);
    }

    /// <summary>Срабатывает, когда совпадение сменилось (появилось, изменилось или пропало).</summary>
    public event Action? MatchChanged;

    /// <summary>Профиль первой совпавшей группы либо null, если ничего не запущено.</summary>
    public string? CurrentMatch
    {
        get
        {
            lock (_gate) return _match;
        }
    }

    public void Configure(IReadOnlyList<ProfileGroup> groups)
    {
        var snapshot = groups.Where(group => group.Programs is { Count: > 0 } && !string.IsNullOrEmpty(group.ProfileName))
            .Select(GroupsEditorState.Clone).ToArray();
        lock (_gate)
        {
            _groups = snapshot;
            if (_timer is not null) UpdateTimer();
        }
        RequestEvaluation();
    }

    private int _intervalMs;

    public void StartPolling(int intervalMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMs);
        lock (_gate)
        {
            _intervalMs = intervalMs;
            _timer ??= new Timer(_ => RequestEvaluation());
            UpdateTimer();
        }
    }

    private void UpdateTimer()
    {
        var period = _groups.Count == 0 ? Timeout.Infinite : _intervalMs;
        _timer!.Change(period, period);
    }

    /// <summary>Прекращает новые запросы и ждёт завершения уже начатого сканирования.</summary>
    public Task StopAsync()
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
            return;
        }

        var changed = false;
        lock (_gate)
        {
            if (!ReferenceEquals(groups, _groups)) return;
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
}

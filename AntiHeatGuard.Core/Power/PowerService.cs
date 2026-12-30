namespace SysTempControl;

/// <summary>Сроки принадлежат сервису, настройки меняет только поток владельца UI.</summary>
internal sealed class PowerService : IDisposable
{
    private readonly object _gate = new();
    private readonly IDiagnosticLog _log;
    private SensorService? _sensors;
    private readonly Timer _timer;
    private readonly WindowsPower _windows = new();
    private readonly OverheatWatch _overheat = new();
    private DateTime? _shutdownAt;
    private DateTime? _awakeUntil;
    private DateTime? _expiredShutdown;
    private DateTime? _expiredAwake;
    private bool _shutdownPending;
    private bool _started;
    private bool _disposed;

    public event Action? Expired;
    public event Action<string>? Failed;

    public PowerService(IDiagnosticLog log)
    {
        _log = log;
        _timer = new Timer(_ => Tick());
    }

    public void Configure(PowerSettings settings, bool restore = false)
    {
        string? failure;
        lock (_gate)
        {
            if (_disposed) return;
            var now = DateTime.Now;
            if (restore)
            {
                // Просроченный таймер из файла не исполняем. Живой таймер потребляет только Tick.
                if (settings.ShutdownAt <= now) settings.ShutdownAt = null;
                if (settings.KeepAwake != "Indefinite" && settings.KeepAwakeUntil <= now)
                    ClearAwake(settings);
                _expiredShutdown = _expiredAwake = null;
            }

            var awakeUntil = settings.KeepAwake is "Indefinite" or "Default" ? null : settings.KeepAwakeUntil;
            if (_expiredShutdown != settings.ShutdownAt) _expiredShutdown = null;
            if (_expiredAwake != awakeUntil) _expiredAwake = null;
            _shutdownAt = _expiredShutdown is null ? settings.ShutdownAt : null;
            _awakeUntil = _expiredAwake is null ? awakeUntil : null;
            _overheat.Configure(settings);
            failure = _windows.SetAwake(settings.KeepAwake == "Indefinite" || _awakeUntil.HasValue);
            if (failure is not null)
            {
                ClearAwake(settings);
                _awakeUntil = null;
            }
            ScheduleTick(now);
        }
        if (failure is not null) ReportFailure(failure);
    }

    // Запоздалое уведомление не должно отменять новый срок, уже выбранный в окне.
    public bool ApplyExpirations(PowerSettings settings)
    {
        lock (_gate)
        {
            if (_disposed) return false;
            var changed = false;
            if (_expiredShutdown.HasValue && _expiredShutdown == settings.ShutdownAt)
            {
                settings.ShutdownAt = null;
                changed = true;
            }
            if (_expiredAwake.HasValue && _expiredAwake == settings.KeepAwakeUntil)
            {
                ClearAwake(settings);
                changed = true;
            }
            _expiredShutdown = _expiredAwake = null;
            return changed;
        }
    }

    private static void ClearAwake(PowerSettings settings)
    {
        settings.KeepAwake = "Default";
        settings.KeepAwakeUntil = null;
    }

    // Успешный повтор обнаружения оборудования не должен пересоздавать таймер питания.
    internal void AttachSensors(SensorService sensors)
    {
        lock (_gate)
        {
            if (_disposed || _sensors is not null) return;
            _sensors = sensors;
            sensors.Sampled += OnSample;
        }
    }

    // Вызывается владельцем до первого ожидания датчиков. Повторный поиск не меняет сроки.
    internal void Start(PowerSettings settings)
    {
        if (_disposed || _started) return;
        _started = true;
        Configure(settings, restore: true);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_sensors is not null) _sensors.Sampled -= OnSample;
            _timer.Dispose();
            _windows.Dispose();
            Expired = null;
            Failed = null;
        }
    }

    // Без активных сроков таймер не просыпается. Смена системного времени учитывается за минуту.
    private void ScheduleTick(DateTime now)
    {
        var next = _shutdownAt;
        if (next is null || _awakeUntil < next) next = _awakeUntil;
        var delay = next.HasValue
            ? (int)Math.Clamp(Math.Ceiling((next.Value - now).TotalMilliseconds), 0, 60_000)
            : Timeout.Infinite;
        _timer.Change(delay, Timeout.Infinite);
    }

    private void Tick()
    {
        bool expired;
        bool shutdown;
        string? failure = null;
        lock (_gate)
        {
            if (_disposed) return;
            var now = DateTime.Now;
            shutdown = _shutdownAt <= now;
            expired = shutdown || _awakeUntil <= now;
            if (shutdown)
            {
                _expiredShutdown = _shutdownAt;
                _shutdownAt = null;
                shutdown = BeginShutdown();
            }
            if (_awakeUntil <= now)
            {
                _expiredAwake = _awakeUntil;
                _awakeUntil = null;
                failure = _windows.SetAwake(false);
            }
            ScheduleTick(now);
        }
        if (shutdown) _ = IssueShutdownAsync("таймер выключения");
        if (expired) Expired?.Invoke();
        if (failure is not null) ReportFailure(failure);
    }

    private void OnSample(ReadOnlySpan<float?> temperatures, long nowMs)
    {
        lock (_gate)
        {
            if (_disposed || !_overheat.Observe(temperatures, nowMs) || !BeginShutdown()) return;
        }
        _ = IssueShutdownAsync("непрерывный перегрев");
    }

    // Совпавшие запросы сводим к одной команде. Новый таймер и новый эпизод независимы.
    private bool BeginShutdown()
    {
        if (_shutdownPending) return false;
        _shutdownPending = true;
        return true;
    }

    private async Task IssueShutdownAsync(string reason)
    {
        string? failure;
        try
        {
            failure = await WindowsPower.RequestShutdownAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            failure = error.Message;
        }
        lock (_gate)
        {
            _shutdownPending = false;
            if (_disposed) return;
        }
        if (failure is not null) ReportFailure(failure);
        else _log.Write($"Windows приняла запрос выключения ({reason}). Отмена в течение 60 секунд: shutdown /a");
    }

    private void ReportFailure(string error)
    {
        _log.Write($"Ошибка управления питанием: {error}");
        Failed?.Invoke(error);
    }
}

using Microsoft.UI.Xaml;
using SysTempControl;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AntiHeatGuard.WinUI;

/// <summary>Таймер выключения, бодрствование и защита от перегрева на UI-потоке.</summary>
internal sealed class PowerService : IDisposable
{
    private const uint EsContinuous = 0x80000000;
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;

    private readonly Action<string> _log;
    private readonly Func<IReadOnlyList<SensorReading>> _readings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly OverheatWatch _overheat = new();
    private PowerSettings _settings = new();
    private bool _shutdownIssued;

    internal event Action? Expired;

    internal PowerService(Action<string> log, Func<IReadOnlyList<SensorReading>> readings)
    {
        _log = log;
        _readings = readings;
        _timer.Tick += (_, _) => Tick();
    }

    internal void Configure(PowerSettings settings)
    {
        var now = DateTime.Now;
        if (settings.ShutdownAt is { } shutdownAt && shutdownAt <= now)
            settings.ShutdownAt = null;
        if (settings.KeepAwake is not ("Default" or "Indefinite")
            && settings.KeepAwakeUntil is { } until && until <= now)
        {
            settings.KeepAwake = "Default";
            settings.KeepAwakeUntil = null;
        }

        _settings = settings;
        ApplyExecutionState();
    }

    internal void Start() => _timer.Start();

    public void Dispose()
    {
        _timer.Stop();
        SetThreadExecutionState(EsContinuous);
    }

    private void Tick()
    {
        var now = DateTime.Now;
        if (_settings.ShutdownAt is { } shutdownAt && !_shutdownIssued && now >= shutdownAt)
        {
            _settings.ShutdownAt = null;
            IssueShutdown("таймер выключения");
            Expired?.Invoke();
            return;
        }

        if (_settings.KeepAwake is not ("Default" or "Indefinite")
            && settingsExpired(now))
        {
            _settings.KeepAwake = "Default";
            _settings.KeepAwakeUntil = null;
            ApplyExecutionState();
            _log("Бодрствование завершено — стандартное поведение питания");
            Expired?.Invoke();
        }

        if (_settings.OverheatProtection && !_shutdownIssued)
        {
            var hot = _readings().Any(reading =>
                reading.Temperature is { } temperature && temperature >= _settings.OverheatTemp);
            if (_overheat.Update(now, hot, TimeSpan.FromSeconds(_settings.OverheatSeconds)))
                IssueShutdown($"перегрев: ≥ {_settings.OverheatTemp:F0}° держалась " +
                    $"{_settings.OverheatSeconds / 60} мин");
        }

        bool settingsExpired(DateTime time) =>
            _settings.KeepAwakeUntil is { } until && time >= until;
    }

    private void ApplyExecutionState()
    {
        var flags = _settings.KeepAwake is "Default"
            ? EsContinuous
            : EsContinuous | EsSystemRequired | EsDisplayRequired;
        SetThreadExecutionState(flags);
    }

    private void IssueShutdown(string reason)
    {
        _shutdownIssued = true;
        _log($"Выключение ПК: {reason}. Отмена в течение 60 секунд: shutdown /a");
        try
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/s /f /t 60")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch (Exception error)
        {
            _log($"Команда выключения не запустилась: {error.Message}");
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint SetThreadExecutionState(uint esFlags);
}

/// <summary>Отслеживает непрерывный перегрев без сброса между завершёнными циклами.</summary>
internal sealed class OverheatWatch
{
    private DateTime? _since;

    internal bool Update(DateTime now, bool hot, TimeSpan duration)
    {
        if (!hot)
        {
            _since = null;
            return false;
        }

        _since ??= now;
        return now - _since.Value >= duration;
    }
}

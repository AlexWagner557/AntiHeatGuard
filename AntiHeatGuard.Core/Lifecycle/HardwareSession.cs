namespace SysTempControl;

/// <summary>Источники принадлежат одной попытке запуска. Повторно открываем только недоступные.</summary>
internal sealed class HardwareSession(AppSettings settings, SettingsStore store, IDiagnosticLog log)
{
    internal PowerService Power { get; } = new(log);
    private bool _stopped;
    internal CoolingModeCoordinator? Cooling { get; private set; }
    internal SensorService? Sensors { get; private set; }
    internal FanService? Fans { get; private set; }
    internal IReadOnlyList<SensorReading> Readings => Sensors?.Readings ?? [];
    internal IReadOnlyList<FanReading> FanReadings => Fans?.Readings ?? [];
    internal string? Error { get; private set; }

    internal async Task OpenAsync(string fanName, CancellationToken token)
    {
        if (_stopped || token.IsCancellationRequested) return;
        Power.Start(settings.Power);
        Error = null;
        var previousSensors = Sensors;
        var previousFans = Fans;
        try
        {
            Sensors ??= await SensorService.CreateAsync(log.Write, token);
            token.ThrowIfCancellationRequested();
            Fans ??= await FanService.CreateAsync(Sensors.Emergency, log.Write, fanName, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Error = error.Message;
            log.Write($"Обнаружение оборудования: {error}");
        }
        if (token.IsCancellationRequested || _stopped) return;

        if (previousSensors != Sensors && Sensors is not null)
        {
            settings.ApplyTo(Readings);
            Power.AttachSensors(Sensors);
            Sensors.StartPolling();
        }
        if (previousFans != Fans && Fans is not null)
        {
            settings.ApplyToFans(FanReadings);
            InitializeCooling();
            Fans.StartPolling();
        }
    }

    internal void InitializeCooling()
    {
        if (Fans is null || store.ReadError is not null || _stopped) return;
        Cooling ??= new CoolingModeCoordinator(settings, Sensors, Fans, store, log);
        Cooling.Initialize();
    }

    internal void ConfigurePower(bool restore = false) => Power.Configure(settings.Power, restore);

    internal bool ApplyExpirations() => Power.ApplyExpirations(settings.Power);

    internal void Detach()
    {
        _stopped = true;
        Power.Dispose();
    }

    internal Task StopAsync() => Task.WhenAll(
        Fans?.StopAsync() ?? Task.CompletedTask,
        Sensors?.StopAsync() ?? Task.CompletedTask);
}

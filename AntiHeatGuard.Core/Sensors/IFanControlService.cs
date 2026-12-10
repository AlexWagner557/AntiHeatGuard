namespace SysTempControl;

/// <summary>Контракт управления вентиляторами для координатора режимов.</summary>
internal interface IFanControlService
{
    IReadOnlyList<FanReading> Readings { get; }
    void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf);
    void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds);
}

/// <summary>Полный порт вентиляторов для приложения, включая жизненный цикл.</summary>
internal interface IFanService : IFanControlService, IReadingSnapshotSource
{
    void StartPolling(int intervalMs = 2000);
    Task StopAsync();
}

namespace SysTempControl;

/// <summary>Источник неизменяемых снимков, применяемых к observable-моделям на UI-потоке.</summary>
internal interface IReadingSnapshotSource
{
    event Action? Changed;
    bool ApplyLatest();
}

/// <summary>Порт службы температур: observable-модели, опрос и остановка.</summary>
internal interface ISensorService : IReadingSnapshotSource
{
    IReadOnlyList<SensorReading> Readings { get; }
    IReadOnlyList<HardwareDevice> Devices { get; }
    float? LatestTemperature(int index);
    void StartPolling(int intervalMs = 2000);
    Task StopAsync();
}

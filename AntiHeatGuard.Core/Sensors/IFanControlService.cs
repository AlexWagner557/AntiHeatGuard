namespace SysTempControl;

/// <summary>Контракт управления вентиляторами для координатора режимов.</summary>
internal interface IFanControlService
{
    IReadOnlyList<FanReading> Readings { get; }
    void Configure(IReadOnlyList<FanRule> rules, Func<string, float?> temperatureOf);
    void SetStaticSpeeds(IReadOnlyDictionary<string, int>? speeds);
}

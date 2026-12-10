namespace SysTempControl;

/// <summary>Источник неизменяемых снимков, применяемых к observable-моделям на UI-потоке.</summary>
internal interface IReadingSnapshotSource
{
    event Action? Changed;
    bool ApplyLatest();
}

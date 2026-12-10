namespace SysTempControl;

/// <summary>Встроенные статические пресеты и работа с привязками к вентиляторам.</summary>
internal static class StaticLibrary
{
    internal const string Quiet = "Тихо";
    internal const string Medium = "Средне";
    internal const string Loud = "Громко";
    internal const string Max = "Максимально";

    internal static List<StaticPreset> Defaults() =>
    [
        new() { Name = Quiet, DefaultPercent = 30 },
        new() { Name = Medium, DefaultPercent = 50 },
        new() { Name = Loud, DefaultPercent = 75 },
        new() { Name = Max, DefaultPercent = 100 },
    ];

    internal static StaticPreset? Find(IReadOnlyList<StaticPreset> presets, string? name) =>
        presets.FirstOrDefault(preset => preset.Name == name);

    /// <summary>
    /// Заполняет в пресетах отсутствующие вентиляторы значением по умолчанию
    /// и вычищает записи о вентиляторах, которых больше нет.
    /// Возвращает true, если что-то изменилось.
    /// </summary>
    internal static bool EnsureFans(List<StaticPreset> presets, IReadOnlyList<FanReading> fans)
    {
        var changed = false;
        var ids = new HashSet<string>(fans.Select(fan => fan.Id), StringComparer.Ordinal);
        foreach (var preset in presets)
        {
            preset.PerFan ??= new Dictionary<string, float>();
            foreach (var fan in fans)
            {
                if (!preset.PerFan.ContainsKey(fan.Id))
                {
                    preset.PerFan[fan.Id] = preset.DefaultPercent;
                    changed = true;
                }
            }

            foreach (var stale in preset.PerFan.Keys.Where(id => !ids.Contains(id)).ToArray())
            {
                preset.PerFan.Remove(stale);
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Итоговая карта «вентилятор → процент» активного пресета для сервиса.</summary>
    internal static Dictionary<string, int> SpeedsOf(StaticPreset preset, IReadOnlyList<FanReading> fans)
    {
        var speeds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var fan in fans)
        {
            var percent = preset.PerFan.TryGetValue(fan.Id, out var value)
                ? value
                : preset.DefaultPercent;
            speeds[fan.Id] = (int)Math.Clamp(Math.Round(percent), 0, 100);
        }
        return speeds;
    }
}

namespace SysTempControl;

/// <summary>Встроенные режимы охлаждения и применение их параметров к правилам.</summary>
internal static class ProfileLibrary
{
    internal const string Moderate = "Умеренный";
    internal const string Optimal = "Оптимальный";
    internal const string Aggressive = "Агрессивный";

    internal static List<CoolingProfile> Defaults() =>
    [
        new()
        {
            Name = Moderate,
            EnterTemp = 80, FullSpeedTemp = 100,
            MinPercent = 40, MaxPercent = 80, BaselinePercent = 25,
            ArmSeconds = 15, DropConfirmSeconds = 5, ReleaseSeconds = 90,
            RampUpSeconds = 15, RampDownSeconds = 20, EasingCurve = EasingFunctions.Linear
        },
        new()
        {
            Name = Optimal,
            EnterTemp = 75, FullSpeedTemp = 100,
            MinPercent = 60, MaxPercent = 100, BaselinePercent = 40,
            ArmSeconds = 10, DropConfirmSeconds = 5, ReleaseSeconds = 60,
            RampUpSeconds = 10, RampDownSeconds = 15, EasingCurve = EasingFunctions.Linear
        },
        new()
        {
            Name = Aggressive,
            EnterTemp = 65, FullSpeedTemp = 95,
            MinPercent = 70, MaxPercent = 100, BaselinePercent = 50,
            ArmSeconds = 3, DropConfirmSeconds = 5, ReleaseSeconds = 30,
            RampUpSeconds = 5, RampDownSeconds = 10, EasingCurve = EasingFunctions.Linear
        },
    ];

    internal static CoolingProfile? Find(IReadOnlyList<CoolingProfile> profiles, string? name) =>
        profiles.FirstOrDefault(profile => profile.Name == name);

    /// <summary>
    /// Приводит имена к непустым уникальным: пустые получают «Режим N»,
    /// дубликаты — числовой суффикс.
    /// </summary>
    internal static void NormalizeNames(IList<CoolingProfile> profiles)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < profiles.Count; index++)
        {
            var name = profiles[index].Name.Trim();
            if (name.Length == 0)
                name = $"Режим {index + 1}";

            if (!used.Add(name))
            {
                var suffix = 2;
                string candidate;
                do
                {
                    candidate = $"{name} ({suffix++})";
                }
                while (!used.Add(candidate));
                name = candidate;
            }

            profiles[index].Name = name;
        }
    }

    /// <summary>
    /// Переносит числовые параметры профиля в правила.
    /// Привязки «вентилятор → датчик» и состояние включения не трогает.
    /// </summary>
    internal static void Apply(CoolingProfile profile, IEnumerable<FanRule> rules)
    {
        foreach (var rule in rules)
        {
            rule.EnterTemp = profile.EnterTemp;
            rule.FullSpeedTemp = profile.FullSpeedTemp;
            rule.MinPercent = profile.MinPercent;
            rule.MaxPercent = profile.MaxPercent;
            rule.BaselinePercent = profile.BaselinePercent;
            rule.ArmSeconds = profile.ArmSeconds;
            rule.DropConfirmSeconds = profile.DropConfirmSeconds;
            rule.ReleaseSeconds = profile.ReleaseSeconds;
            rule.RampUpSeconds = profile.RampUpSeconds;
            rule.RampDownSeconds = profile.RampDownSeconds;
            rule.EasingCurve = EasingFunctions.Normalize(profile.EasingCurve);
        }
    }
}

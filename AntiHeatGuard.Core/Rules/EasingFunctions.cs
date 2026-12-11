namespace SysTempControl;

/// <summary>Функции плавности easings.net: прогресс времени 0…1 → прогресс значения.</summary>
internal static class EasingFunctions
{
    internal const string Linear = "linear";

    internal static IReadOnlyList<string> Names { get; } =
    [
        Linear,
        "easeInSine", "easeOutSine", "easeInOutSine",
        "easeInQuad", "easeOutQuad", "easeInOutQuad",
        "easeInCubic", "easeOutCubic", "easeInOutCubic",
        "easeInQuart", "easeOutQuart", "easeInOutQuart",
        "easeInQuint", "easeOutQuint", "easeInOutQuint",
        "easeInExpo", "easeOutExpo", "easeInOutExpo",
        "easeInCirc", "easeOutCirc", "easeInOutCirc",
        "easeInBack", "easeOutBack", "easeInOutBack",
        "easeInElastic", "easeOutElastic", "easeInOutElastic",
        "easeInBounce", "easeOutBounce", "easeInOutBounce"
    ];

    internal static string Normalize(string? name) =>
        name is not null && Names.Contains(name, StringComparer.Ordinal) ? name : Linear;

    /// <summary>Формулы: https://easings.net/ru. Неизвестное имя означает линейный режим.</summary>
    internal static double Evaluate(string? name, double progress)
    {
        var x = Math.Clamp(progress, 0, 1);
        const double c1 = 1.70158;
        const double c2 = c1 * 1.525;
        const double c3 = c1 + 1;
        const double c4 = 2 * Math.PI / 3;
        const double c5 = 2 * Math.PI / 4.5;

        return Normalize(name) switch
        {
            "easeInSine" => 1 - Math.Cos(x * Math.PI / 2),
            "easeOutSine" => Math.Sin(x * Math.PI / 2),
            "easeInOutSine" => -(Math.Cos(Math.PI * x) - 1) / 2,
            "easeInQuad" => x * x,
            "easeOutQuad" => 1 - (1 - x) * (1 - x),
            "easeInOutQuad" => x < 0.5 ? 2 * x * x : 1 - Math.Pow(-2 * x + 2, 2) / 2,
            "easeInCubic" => x * x * x,
            "easeOutCubic" => 1 - Math.Pow(1 - x, 3),
            "easeInOutCubic" => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2,
            "easeInQuart" => Math.Pow(x, 4),
            "easeOutQuart" => 1 - Math.Pow(1 - x, 4),
            "easeInOutQuart" => x < 0.5 ? 8 * Math.Pow(x, 4) : 1 - Math.Pow(-2 * x + 2, 4) / 2,
            "easeInQuint" => Math.Pow(x, 5),
            "easeOutQuint" => 1 - Math.Pow(1 - x, 5),
            "easeInOutQuint" => x < 0.5 ? 16 * Math.Pow(x, 5) : 1 - Math.Pow(-2 * x + 2, 5) / 2,
            "easeInExpo" => x == 0 ? 0 : Math.Pow(2, 10 * x - 10),
            "easeOutExpo" => x == 1 ? 1 : 1 - Math.Pow(2, -10 * x),
            "easeInOutExpo" => x == 0 ? 0 : x == 1 ? 1 : x < 0.5
                ? Math.Pow(2, 20 * x - 10) / 2
                : (2 - Math.Pow(2, -20 * x + 10)) / 2,
            "easeInCirc" => 1 - Math.Sqrt(1 - Math.Pow(x, 2)),
            "easeOutCirc" => Math.Sqrt(1 - Math.Pow(x - 1, 2)),
            "easeInOutCirc" => x < 0.5
                ? (1 - Math.Sqrt(1 - Math.Pow(2 * x, 2))) / 2
                : (Math.Sqrt(1 - Math.Pow(-2 * x + 2, 2)) + 1) / 2,
            "easeInBack" => c3 * x * x * x - c1 * x * x,
            "easeOutBack" => 1 + c3 * Math.Pow(x - 1, 3) + c1 * Math.Pow(x - 1, 2),
            "easeInOutBack" => x < 0.5
                ? Math.Pow(2 * x, 2) * ((c2 + 1) * 2 * x - c2) / 2
                : (Math.Pow(2 * x - 2, 2) * ((c2 + 1) * (x * 2 - 2) + c2) + 2) / 2,
            "easeInElastic" => x == 0 ? 0 : x == 1 ? 1
                : -Math.Pow(2, 10 * x - 10) * Math.Sin((x * 10 - 10.75) * c4),
            "easeOutElastic" => x == 0 ? 0 : x == 1 ? 1
                : Math.Pow(2, -10 * x) * Math.Sin((x * 10 - 0.75) * c4) + 1,
            "easeInOutElastic" => x == 0 ? 0 : x == 1 ? 1 : x < 0.5
                ? -(Math.Pow(2, 20 * x - 10) * Math.Sin((20 * x - 11.125) * c5)) / 2
                : Math.Pow(2, -20 * x + 10) * Math.Sin((20 * x - 11.125) * c5) / 2 + 1,
            "easeInBounce" => 1 - BounceOut(1 - x),
            "easeOutBounce" => BounceOut(x),
            "easeInOutBounce" => x < 0.5
                ? (1 - BounceOut(1 - 2 * x)) / 2
                : (1 + BounceOut(2 * x - 1)) / 2,
            _ => x
        };
    }

    private static double BounceOut(double x)
    {
        const double n1 = 7.5625;
        const double d1 = 2.75;
        if (x < 1 / d1) return n1 * x * x;
        if (x < 2 / d1)
        {
            x -= 1.5 / d1;
            return n1 * x * x + 0.75;
        }
        if (x < 2.5 / d1)
        {
            x -= 2.25 / d1;
            return n1 * x * x + 0.9375;
        }
        x -= 2.625 / d1;
        return n1 * x * x + 0.984375;
    }
}

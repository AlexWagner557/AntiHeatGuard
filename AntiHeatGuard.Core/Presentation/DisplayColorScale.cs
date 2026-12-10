namespace SysTempControl;

public readonly record struct DisplayColor(byte R, byte G, byte B);

/// <summary>Единый градиент значений для виджета и иконок трея.</summary>
public static class DisplayColorScale
{
    private static readonly DisplayColor[] GradientColors =
    [
        new(41, 182, 246),
        new(102, 187, 106),
        new(255, 213, 79),
        new(255, 138, 60),
        new(239, 83, 80)
    ];

    private static readonly DisplayColor UnknownColor = new(117, 117, 117);

    public static DisplayColor ForValue(float? value, float[] thresholds)
    {
        if (value is not { } current || !float.IsFinite(current) || thresholds.Length != GradientColors.Length)
            return UnknownColor;
        if (current <= thresholds[0]) return GradientColors[0];
        if (current >= thresholds[^1]) return GradientColors[^1];

        for (var index = 0; index < thresholds.Length - 1; index++)
        {
            if (current > thresholds[index + 1]) continue;
            var fraction = (current - thresholds[index]) / (thresholds[index + 1] - thresholds[index]);
            return Lerp(GradientColors[index], GradientColors[index + 1], fraction);
        }
        return GradientColors[^1];
    }

    private static DisplayColor Lerp(DisplayColor from, DisplayColor to, float fraction) => new(
        (byte)(from.R + (to.R - from.R) * fraction),
        (byte)(from.G + (to.G - from.G) * fraction),
        (byte)(from.B + (to.B - from.B) * fraction));
}

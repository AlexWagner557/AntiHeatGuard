namespace SysTempControl.Tests;

public sealed class EasingFunctionsTests
{
    [Fact]
    public void AllCurvesHaveExactEndpoints()
    {
        Assert.Equal(31, EasingFunctions.Names.Count);
        foreach (var name in EasingFunctions.Names)
        {
            Assert.Equal(0, EasingFunctions.Evaluate(name, 0), 10);
            Assert.Equal(1, EasingFunctions.Evaluate(name, 1), 10);
        }
    }

    [Fact]
    public void MissingOrUnknownCurveFallsBackToLinear()
    {
        Assert.Equal(0.25, EasingFunctions.Evaluate(null, 0.25));
        Assert.Equal(0.75, EasingFunctions.Evaluate("unknown", 0.75));
        Assert.Equal(EasingFunctions.Linear, EasingFunctions.Normalize(null));
        Assert.Equal(EasingFunctions.Linear, EasingFunctions.Normalize("unknown"));
    }

    [Fact]
    public void MathematicalCurvesMatchReferenceValues()
    {
        Assert.Equal(0.25, EasingFunctions.Evaluate("easeInQuad", 0.5), 10);
        Assert.Equal(0.75, EasingFunctions.Evaluate("easeOutQuad", 0.5), 10);
        Assert.Equal(0.5, EasingFunctions.Evaluate("easeInOutSine", 0.5), 10);
        Assert.Equal(0.875, EasingFunctions.Evaluate("easeOutCubic", 0.5), 10);
    }
}

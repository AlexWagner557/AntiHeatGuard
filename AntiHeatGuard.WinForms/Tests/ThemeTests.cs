namespace SysTempControl.Tests;

public sealed class ThemeTests
{
    [Fact]
    public void ParseColorReadsHex()
    {
        var map = new Dictionary<string, string> { ["Accent"] = "#FF0000" };

        Assert.Equal(Color.FromArgb(255, 0, 0).ToArgb(), UiTheme.ParseColor(map, "Accent").ToArgb());
    }

    [Fact]
    public void ParseColorFallsBackToBuiltinOnGarbage()
    {
        var map = new Dictionary<string, string> { ["Accent"] = "не-цвет" };

        // Не Magenta-признак отсутствия ключа и не исключение — встроенный акцент.
        Assert.NotEqual(Color.Magenta.ToArgb(), UiTheme.ParseColor(map, "Accent").ToArgb());
    }

    [Fact]
    public void ParseColorFallsBackWhenKeyMissing()
    {
        var map = new Dictionary<string, string>();

        Assert.NotEqual(Color.Magenta.ToArgb(), UiTheme.ParseColor(map, "Card").ToArgb());
    }
}

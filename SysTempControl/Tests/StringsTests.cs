namespace SysTempControl.Tests;

public sealed class StringsTests
{
    [Fact]
    public void BuiltinFallbackCoversAllKeysBetweenLanguages()
    {
        // Ключи, известные только одному языку, теряются при смене — словари должны совпадать.
        Assert.Equal(
            BuiltInStrings.Russian.Keys.OrderBy(key => key, StringComparer.Ordinal),
            BuiltInStrings.English.Keys.OrderBy(key => key, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("ru", "Режим отображения")]
    [InlineData("en", "Display mode")]
    public void LoadReturnsBuiltinWhenFileMissing(string code, string expected)
    {
        var strings = Strings.Load(code);

        Assert.Equal(expected, strings.T("menu.displayMode"));
    }

    [Fact]
    public void UnknownKeyFallsBackToRussianBuiltinThenToKey()
    {
        var strings = Strings.Load("en");

        Assert.Equal("Fans", strings.T("menu.fans"));
        Assert.Equal("нет.такого.ключа", strings.T("нет.такого.ключа"));
    }

    [Fact]
    public void FileOverridesBuiltin()
    {
        var directory = Strings.DirectoryPath;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "test-locale.json");
        try
        {
            File.WriteAllText(path, "{\"language.name\":\"Test\",\"menu.exit\":\"Quit\"}");
            var strings = Strings.Load("test-locale");

            Assert.Equal("Quit", strings.T("menu.exit"));
            // Не заданный в файле ключ — фолбэк на русский встроенный.
            Assert.Equal(BuiltInStrings.Russian["menu.fans"], strings.T("menu.fans"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AvailableIncludesBuiltinLanguages()
    {
        var available = Strings.Available();

        Assert.Contains(available, language => language.Code == "ru");
        Assert.Contains(available, language => language.Code == "en");
    }

    [Theory]
    [InlineData("ru", "Умеренный", "Тихо")]
    [InlineData("en", "Moderate", "Quiet")]
    public void ModeNameTranslatesBuiltinModes(string code, string profile, string preset)
    {
        var strings = Strings.Load(code);

        Assert.Equal(profile, strings.ModeName(ProfileLibrary.Moderate));
        Assert.Equal(preset, strings.ModeName(StaticLibrary.Quiet));
        Assert.Equal("Мой режим", strings.ModeName("Мой режим"));
    }
}

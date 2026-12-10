namespace SysTempControl.Tests;

public sealed class GroupProfileMonitorTests
{
    private static ProfileGroup Group(string name, string profile, params string[] programs) => new()
    {
        Name = name,
        ProfileName = profile,
        Programs = [.. programs]
    };

    private static HashSet<string> Processes(params string[] names) =>
        new(names, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void FirstMatchingGroupWins()
    {
        var groups = new List<ProfileGroup>
        {
            Group("Игры", "Агрессивный", "game.exe"),
            Group("Рендер", "Оптимальный", "game.exe", "blender.exe")
        };

        Assert.Equal("Агрессивный", GroupProfileMonitor.Match(groups, Processes("game")));
    }

    [Fact]
    public void SkipsGroupsWithoutProfileOrPrograms()
    {
        var groups = new List<ProfileGroup>
        {
            Group("Без профиля", "", "game.exe"),
            Group("Без программ", "Оптимальный"),
            Group("Рабочая", "Умеренный", "code.exe")
        };

        Assert.Equal("Умеренный", GroupProfileMonitor.Match(groups, Processes("game", "code")));
    }

    [Fact]
    public void ReturnsNullWhenNothingRuns()
    {
        var groups = new List<ProfileGroup> { Group("Игры", "Агрессивный", "game.exe") };

        Assert.Null(GroupProfileMonitor.Match(groups, Processes("notepad")));
        Assert.Null(GroupProfileMonitor.Match([], Processes("game")));
    }

    [Theory]
    [InlineData("game.exe")]
    [InlineData("GAME.EXE")]
    [InlineData("game")]
    [InlineData(@"C:\Games\game.exe")]
    public void ProgramMatchesByProcessName(string entry)
    {
        Assert.True(GroupProfileMonitor.ProgramMatches(entry, Processes("Game")));
        Assert.False(GroupProfileMonitor.ProgramMatches(entry, Processes("other")));
    }

    [Fact]
    public void EmptyEntryDoesNotMatch()
    {
        Assert.False(GroupProfileMonitor.ProgramMatches("  ", Processes("game")));
    }
}

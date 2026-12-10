namespace SysTempControl.Tests;

public sealed class GroupsEditorStateTests
{
    [Fact]
    public void AddMoveAndDeleteMaintainSelectionAndPriority()
    {
        var state = new GroupsEditorState(
            [Group("A"), Group("B"), Group("C")],
            [new CoolingProfile { Name = "Оптимальный" }], []);
        state.CurrentIndex = 1;

        Assert.Equal(2, state.MoveCurrent(1));
        Assert.Equal(["A", "C", "B"], state.Items.Select(group => group.Name));
        Assert.Equal(2, state.MoveCurrent(1));

        var added = state.Add();
        Assert.Equal("Новая группа", added.Name);
        Assert.Equal("Оптимальный", added.ProfileName);
        Assert.Equal(3, state.CurrentIndex);

        Assert.Equal(2, state.DeleteCurrent());
        Assert.Equal(["A", "C", "B"], state.Items.Select(group => group.Name));
    }

    [Fact]
    public void CompleteCreatesUniqueNamesAndRepairsUnknownModes()
    {
        var state = new GroupsEditorState(
        [
            new ProfileGroup { Name = " Игры ", ProfileName = "missing", Programs = ["game.exe"] },
            new ProfileGroup { Name = "игры", ProfileName = "Тихо", Programs = [] },
            new ProfileGroup { Name = " ", ProfileName = "Оптимальный", Programs = [] }
        ],
        [new CoolingProfile { Name = "Оптимальный" }],
        [new StaticPreset { Name = "Тихо" }]);

        var result = state.Complete();

        Assert.Equal(["Игры", "игры (2)", "Группа 3"], result.Select(group => group.Name));
        Assert.Equal("Оптимальный", result[0].ProfileName);
        Assert.Equal("Тихо", result[1].ProfileName);
        Assert.Equal("Оптимальный", result[2].ProfileName);
        Assert.NotSame(state.Items[0], result[0]);
        Assert.NotSame(state.Items[0].Programs, result[0].Programs);
    }

    [Fact]
    public void DeleteLastGroupLeavesNoSelection()
    {
        var state = new GroupsEditorState([Group("Единственная")], [], []);
        state.CurrentIndex = 0;

        Assert.Equal(-1, state.DeleteCurrent());
        Assert.Empty(state.Items);
        Assert.Null(state.Current);
    }

    private static ProfileGroup Group(string name) => new()
    {
        Name = name,
        ProfileName = "Оптимальный",
        Programs = []
    };
}

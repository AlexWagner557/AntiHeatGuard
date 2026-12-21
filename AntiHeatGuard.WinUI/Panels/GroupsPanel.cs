using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Отображение GroupsEditorState; приоритет и валидация находятся в Core.</summary>
internal sealed class GroupsPanel : UserControl
{
    private readonly GroupsEditorState _state;
    private readonly IReadOnlyList<string> _modeNames;
    private readonly ListBox _selector = new() { MinHeight = 330 };
    private readonly TextBox _name = new() { MinWidth = 300 };
    private readonly ComboBox _mode = new() { MinWidth = 300 };
    private readonly TextBox _programs = new()
    {
        MinWidth = 300,
        Height = 130,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap
    };
    private readonly Button _delete = new()
    {
        Content = Loc.T("common.delete"),
        MinWidth = 0,
        MinHeight = 42,
        Margin = new Thickness(1),
        Padding = new Thickness(10, 8, 10, 8)
    };
    private readonly Button _up = new() { Content = "↑", Width = 44, MinHeight = 42, Margin = new Thickness(1) };
    private readonly Button _down = new() { Content = "↓", Width = 44, MinHeight = 42, Margin = new Thickness(1) };
    private bool _updating;

    internal event Action<IReadOnlyList<ProfileGroup>>? Saved;
    internal event Action? Cancelled;

    internal GroupsPanel(IReadOnlyList<ProfileGroup> groups,
        IReadOnlyList<CoolingProfile> profiles, Action close)
    {
        _state = new GroupsEditorState(groups, profiles);
        _modeNames = profiles.Select(profile => profile.Name).ToList();

        var left = new StackPanel { Spacing = 10, MinWidth = 240 };
        left.Children.Add(_selector);
        var manage = new Grid { ColumnSpacing = 8, Margin = new Thickness(2) };
        manage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        manage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        manage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        manage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var add = new Button
        {
            Content = Loc.T("common.add"),
            MinWidth = 0,
            MinHeight = 42,
            Margin = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8)
        };
        add.Click += (_, _) => AddGroup();
        _delete.Click += (_, _) => DeleteGroup();
        _up.Click += (_, _) => MoveGroup(-1);
        _down.Click += (_, _) => MoveGroup(1);
        manage.Children.Add(add);
        Grid.SetColumn(_delete, 1);
        manage.Children.Add(_delete);
        Grid.SetColumn(_up, 2);
        manage.Children.Add(_up);
        Grid.SetColumn(_down, 3);
        manage.Children.Add(_down);
        left.Children.Add(manage);
        left.Children.Add(new TextBlock
        {
            Text = Loc.T("groups.priority"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        var right = new StackPanel { Spacing = 10, MinWidth = 300 };
        AddRow(right, Loc.T("groups.name"), _name);
        AddRow(right, Loc.T("groups.coolingMode"), _mode);
        AddRow(right, Loc.T("groups.programsOnePerLine"), _programs);
        right.Children.Add(new TextBlock
        {
            Text = Loc.T("groups.hintDetailed"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        var columns = new Grid { ColumnSpacing = 22 };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        columns.Children.Add(left);
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);
        Content = new SidePanel(Loc.T("groups.title"), columns, Loc.T("common.save"),
            CommitAndValidate, () => { Cancelled?.Invoke(); close(); });

        foreach (var name in _modeNames) _mode.Items.Add(name);
        foreach (var group in _state.Items) _selector.Items.Add(DisplayText(group));
        _selector.SelectionChanged += (_, _) =>
        {
            if (!_updating) ShowGroup(_selector.SelectedIndex);
        };
        ShowGroup(_state.Items.Count > 0 ? 0 : -1);
        if (_selector.Items.Count > 0) _selector.SelectedIndex = 0;
    }

    private void ShowGroup(int index)
    {
        CommitCurrent();
        _state.CurrentIndex = index;
        LoadCurrent();
    }

    private void LoadCurrent()
    {
        var index = _state.CurrentIndex;
        var group = _state.Current;
        var valid = group is not null;
        _name.IsEnabled = _mode.IsEnabled = _programs.IsEnabled = valid;
        _delete.IsEnabled = valid;
        _up.IsEnabled = valid && index > 0;
        _down.IsEnabled = valid && index < _state.Items.Count - 1;
        _updating = true;
        if (group is null)
        {
            _name.Text = "";
            _programs.Text = "";
            _mode.SelectedIndex = -1;
        }
        else
        {
            _name.Text = group.Name;
            _mode.SelectedItem = group.ProfileName;
            if (_mode.SelectedIndex < 0 && _mode.Items.Count > 0) _mode.SelectedIndex = 0;
            _programs.Text = string.Join(Environment.NewLine, group.Programs ?? []);
        }
        _updating = false;
    }

    private void AddGroup()
    {
        CommitCurrent();
        var group = _state.Add();
        group.Name = Loc.T("groups.newName");
        _updating = true;
        _selector.Items.Add(DisplayText(group));
        _selector.SelectedIndex = _state.CurrentIndex;
        _updating = false;
        LoadCurrent();
    }

    private void DeleteGroup()
    {
        if (_state.Current is null) return;
        var removed = _state.CurrentIndex;
        _state.DeleteCurrent();
        _updating = true;
        _selector.Items.RemoveAt(removed);
        _selector.SelectedIndex = _state.CurrentIndex;
        _updating = false;
        LoadCurrent();
    }

    private void MoveGroup(int delta)
    {
        if (_state.Current is null) return;
        CommitCurrent();
        var previous = _state.CurrentIndex;
        var target = _state.MoveCurrent(delta);
        if (target == previous) return;
        _updating = true;
        _selector.Items[previous] = DisplayText(_state.Items[previous]);
        _selector.Items[target] = DisplayText(_state.Items[target]);
        _selector.SelectedIndex = target;
        _updating = false;
        LoadCurrent();
    }

    private void CommitCurrent()
    {
        if (_updating || _state.Current is not { } group) return;
        var name = _name.Text.Trim();
        if (name.Length > 0) group.Name = name;
        group.ProfileName = _mode.SelectedItem as string
            ?? (_modeNames.Count > 0 ? _modeNames[0] : "");
        group.Programs = _programs.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _updating = true;
        _selector.Items[_state.CurrentIndex] = DisplayText(group);
        _updating = false;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        if (_state.Complete() is { } groups) Saved?.Invoke(groups);
    }

    private static string DisplayText(ProfileGroup group) =>
        group.ProfileName is { Length: > 0 } profile ? $"{group.Name} → {profile}" : group.Name;

    private static void AddRow(StackPanel panel, string label, FrameworkElement editor)
    {
        panel.Children.Add(new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(editor);
    }
}

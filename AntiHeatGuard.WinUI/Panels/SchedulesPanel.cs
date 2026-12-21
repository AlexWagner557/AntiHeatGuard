using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Редактор ежедневного запуска программ; состояние и проверка находятся в Core.</summary>
internal sealed class SchedulesPanel : UserControl
{
    private readonly ScheduleEditorState _state;
    private readonly IntPtr _owner;
    private readonly ListBox _selector = new() { MinHeight = 350 };
    private readonly TextBox _name = new() { MinWidth = 360 };
    private readonly TextBox _path = new() { MinWidth = 360 };
    private readonly TextBox _arguments = new() { MinWidth = 360 };
    private readonly TimePicker _time = new() { MinWidth = 180 };
    private readonly ToggleSwitch _enabled = new()
    {
        OnContent = Loc.T("common.enabled"),
        OffContent = Loc.T("common.disabled")
    };
    private readonly Button _delete = new() { Content = Loc.T("common.delete"), MinWidth = 128, MinHeight = 40 };
    private readonly TextBlock _validation = new()
    {
        Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.OrangeRed),
        TextWrapping = TextWrapping.Wrap
    };
    private bool _updating;

    internal event Action<IReadOnlyList<ScheduledProgram>>? Saved;

    internal SchedulesPanel(IEnumerable<ScheduledProgram> programs, IntPtr owner, Action close)
    {
        _state = new ScheduleEditorState(programs);
        _owner = owner;

        var left = new StackPanel { Spacing = 10, MinWidth = 260 };
        left.Children.Add(_selector);
        var manage = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var add = new Button { Content = Loc.T("common.add"), MinWidth = 132, MinHeight = 40 };
        add.Click += (_, _) => AddProgram();
        _delete.Click += (_, _) => DeleteProgram();
        manage.Children.Add(add);
        manage.Children.Add(_delete);
        left.Children.Add(manage);
        left.Children.Add(new TextBlock
        {
            Text = Loc.T("schedules.itemDescription"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        var browse = new Button { Content = Loc.T("common.browse"), MinWidth = 104, MinHeight = 36 };
        browse.Click += (_, _) => Browse();
        var pathRow = new Grid { ColumnSpacing = 8 };
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pathRow.Children.Add(_path);
        Grid.SetColumn(browse, 1);
        pathRow.Children.Add(browse);

        var right = new StackPanel { Spacing = 10, MinWidth = 400 };
        AddRow(right, Loc.T("schedules.taskName"), _name);
        AddRow(right, Loc.T("schedules.programPath"), pathRow);
        AddRow(right, Loc.T("schedules.arguments"), _arguments);
        AddRow(right, Loc.T("schedules.dailyTime"), _time);
        right.Children.Add(_enabled);

        var columns = new Grid { ColumnSpacing = 24 };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
        columns.Children.Add(left);
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);
        var body = new StackPanel { Spacing = 14 };
        body.Children.Add(columns);
        body.Children.Add(_validation);
        Content = new SidePanel(Loc.T("schedules.editorTitle"), body, Loc.T("common.save"), CommitAndValidate, close);

        _selector.SelectionChanged += (_, _) =>
        {
            if (!_updating) ShowProgram(_selector.SelectedIndex);
        };
        foreach (var program in _state.Items) _selector.Items.Add(DisplayText(program));
        ShowProgram(_state.Items.Count > 0 ? 0 : -1);
        if (_selector.Items.Count > 0) _selector.SelectedIndex = 0;
    }

    private void Browse()
    {
        if (NativeFileDialog.OpenExecutable(_owner) is { } path) _path.Text = path;
    }

    private void ShowProgram(int index)
    {
        CommitCurrent();
        _state.CurrentIndex = index;
        LoadCurrent();
    }

    private void LoadCurrent()
    {
        var program = _state.Current;
        var valid = program is not null;
        _name.IsEnabled = _path.IsEnabled = _arguments.IsEnabled = _time.IsEnabled = _enabled.IsEnabled = valid;
        _delete.IsEnabled = valid;
        _updating = true;
        if (program is null)
        {
            _name.Text = _path.Text = _arguments.Text = "";
            _time.Time = new TimeSpan(8, 0, 0);
            _enabled.IsOn = false;
        }
        else
        {
            _name.Text = program.Name;
            _path.Text = program.Path;
            _arguments.Text = program.Arguments;
            _time.Time = ScheduleTime.TryParse(program.Time, out var time) ? time : new TimeSpan(8, 0, 0);
            _enabled.IsOn = program.Enabled;
        }
        _updating = false;
    }

    private void AddProgram()
    {
        CommitCurrent();
        var program = _state.Add();
        program.Name = Loc.T("schedules.newTask", _state.Items.Count);
        _updating = true;
        _selector.Items.Add(DisplayText(program));
        _selector.SelectedIndex = _state.CurrentIndex;
        _updating = false;
        LoadCurrent();
    }

    private void DeleteProgram()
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

    private void CommitCurrent()
    {
        if (_updating || _state.Current is not { } program) return;
        program.Name = _name.Text.Trim();
        program.Path = _path.Text.Trim().Trim('"');
        program.Arguments = _arguments.Text.Trim();
        program.Time = _time.Time.ToString(@"hh\:mm");
        program.Enabled = _enabled.IsOn;
        _updating = true;
        _selector.Items[_state.CurrentIndex] = DisplayText(program);
        _updating = false;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        if (_state.Complete() is { } programs)
        {
            _validation.Text = "";
            Saved?.Invoke(programs);
        }
        else
        {
            _validation.Text = Loc.T("schedules.validation");
        }
    }

    private static string DisplayText(ScheduledProgram program) =>
        $"{(program.Enabled ? "●" : "○")} {program.Name} — {program.Time}";

    private static void AddRow(StackPanel panel, string label, FrameworkElement editor)
    {
        panel.Children.Add(new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(editor);
    }
}

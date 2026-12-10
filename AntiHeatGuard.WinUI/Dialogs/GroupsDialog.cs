using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Группы программ и приоритет автоматического выбора режима охлаждения.</summary>
internal sealed class GroupsDialog : ContentDialog
{
    private readonly List<ProfileGroup> _copies;
    private readonly List<string> _modeNames;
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
    private readonly Button _delete = new() { Content = "Удалить", MinWidth = 100 };
    private readonly Button _up = new() { Content = "↑", MinWidth = 48 };
    private readonly Button _down = new() { Content = "↓", MinWidth = 48 };
    private int _current = -1;
    private bool _updating;

    internal List<ProfileGroup>? Result { get; private set; }

    internal GroupsDialog(IReadOnlyList<ProfileGroup> groups, IReadOnlyList<CoolingProfile> profiles,
        IReadOnlyList<StaticPreset> presets)
    {
        _copies = groups.Select(Clone).ToList();
        _modeNames = profiles.Select(profile => profile.Name)
            .Concat(presets.Select(preset => preset.Name)).ToList();

        Title = "Группы программ";
        PrimaryButtonText = "Сохранить";
        CloseButtonText = "Отмена";
        DefaultButton = ContentDialogButton.Primary;
        MinWidth = 820;
        MaxHeight = 720;

        var left = new StackPanel { Spacing = 10, MinWidth = 260 };
        left.Children.Add(_selector);
        var manage = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var add = new Button { Content = "Добавить", MinWidth = 100 };
        add.Click += (_, _) => AddGroup();
        _delete.Click += (_, _) => DeleteGroup();
        _up.Click += (_, _) => MoveGroup(-1);
        _down.Click += (_, _) => MoveGroup(1);
        manage.Children.Add(add);
        manage.Children.Add(_delete);
        manage.Children.Add(_up);
        manage.Children.Add(_down);
        left.Children.Add(manage);
        left.Children.Add(new TextBlock
        {
            Text = "Порядок сверху вниз — приоритет при одновременно запущенных программах.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        var right = new StackPanel { Spacing = 10, MinWidth = 340 };
        AddRow(right, "Название группы", _name);
        AddRow(right, "Режим охлаждения", _mode);
        AddRow(right, "Программы — по одной на строку", _programs);
        right.Children.Add(new TextBlock
        {
            Text = "Можно указать game, game.exe или полный путь к exe. Сравнение выполняется по имени процесса без учёта регистра.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        var columns = new Grid { ColumnSpacing = 22 };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.85, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        columns.Children.Add(left);
        Grid.SetColumn(right, 1);
        columns.Children.Add(right);
        Content = new ScrollViewer { Content = columns, MaxHeight = 580 };

        foreach (var name in _modeNames) _mode.Items.Add(name);
        foreach (var group in _copies) _selector.Items.Add(DisplayText(group));
        _selector.SelectionChanged += (_, _) =>
        {
            if (!_updating) ShowGroup(_selector.SelectedIndex);
        };
        PrimaryButtonClick += (_, _) => CommitAndValidate();
        ShowGroup(_copies.Count > 0 ? 0 : -1);
        if (_selector.Items.Count > 0) _selector.SelectedIndex = 0;
    }

    private void ShowGroup(int index)
    {
        CommitCurrent();
        _current = index;
        var valid = index >= 0 && index < _copies.Count;
        _name.IsEnabled = _mode.IsEnabled = _programs.IsEnabled = valid;
        _delete.IsEnabled = valid;
        _up.IsEnabled = valid && index > 0;
        _down.IsEnabled = valid && index < _copies.Count - 1;
        if (!valid)
        {
            _updating = true;
            _name.Text = "";
            _programs.Text = "";
            _mode.SelectedIndex = -1;
            _updating = false;
            return;
        }

        _updating = true;
        var group = _copies[index];
        _name.Text = group.Name;
        _mode.SelectedItem = group.ProfileName;
        if (_mode.SelectedIndex < 0 && _mode.Items.Count > 0) _mode.SelectedIndex = 0;
        _programs.Text = string.Join(Environment.NewLine, group.Programs ?? []);
        _updating = false;
    }

    private void AddGroup()
    {
        CommitCurrent();
        var group = new ProfileGroup
        {
            Name = UniqueName("Новая группа"),
            ProfileName = _modeNames.FirstOrDefault() ?? "",
            Programs = []
        };
        _copies.Add(group);
        _updating = true;
        _selector.Items.Add(DisplayText(group));
        _updating = false;
        _selector.SelectedIndex = _copies.Count - 1;
    }

    private void DeleteGroup()
    {
        if (_current < 0 || _current >= _copies.Count) return;
        var removed = _current;
        _copies.RemoveAt(removed);
        _updating = true;
        _selector.Items.RemoveAt(removed);
        _updating = false;
        _current = -1;
        if (_copies.Count > 0) _selector.SelectedIndex = Math.Min(removed, _copies.Count - 1);
        else ShowGroup(-1);
    }

    private void MoveGroup(int delta)
    {
        var index = _current;
        var target = index + delta;
        if (index < 0 || target < 0 || target >= _copies.Count) return;
        CommitCurrent();
        (_copies[index], _copies[target]) = (_copies[target], _copies[index]);
        _updating = true;
        _selector.Items[index] = DisplayText(_copies[index]);
        _selector.Items[target] = DisplayText(_copies[target]);
        _updating = false;
        _selector.SelectedIndex = target;
    }

    private void CommitCurrent()
    {
        if (_updating || _current < 0 || _current >= _copies.Count) return;
        var group = _copies[_current];
        var name = _name.Text.Trim();
        if (name.Length > 0) group.Name = name;
        group.ProfileName = _mode.SelectedItem as string ?? _modeNames.FirstOrDefault() ?? "";
        group.Programs = _programs.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _updating = true;
        _selector.Items[_current] = DisplayText(group);
        _updating = false;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < _copies.Count; index++)
        {
            var name = _copies[index].Name.Trim();
            if (name.Length == 0) name = $"Группа {index + 1}";
            if (!used.Add(name))
            {
                var suffix = 2;
                string candidate;
                do candidate = $"{name} ({suffix++})";
                while (!used.Add(candidate));
                name = candidate;
            }
            _copies[index].Name = name;
            if (!_modeNames.Contains(_copies[index].ProfileName))
                _copies[index].ProfileName = _modeNames.FirstOrDefault() ?? "";
        }
        Result = _copies.Select(Clone).ToList();
    }

    private string UniqueName(string baseName)
    {
        var names = new HashSet<string>(_copies.Select(group => group.Name), StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }

    private static string DisplayText(ProfileGroup group) =>
        group.ProfileName is { Length: > 0 } profile ? $"{group.Name} → {profile}" : group.Name;

    private static void AddRow(StackPanel panel, string label, FrameworkElement editor)
    {
        panel.Children.Add(new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(editor);
    }

    private static ProfileGroup Clone(ProfileGroup source) => new()
    {
        Name = source.Name,
        ProfileName = source.ProfileName,
        Programs = new List<string>(source.Programs ?? [])
    };
}

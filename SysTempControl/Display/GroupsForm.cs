namespace SysTempControl;

/// <summary>
/// Редактор групп программ: каждая группа привязана к одному режиму охлаждения
/// и включает его, пока запущена хотя бы одна программа из её списка.
/// Правит копии и только по OK переносит изменения в настройки.
/// Порядок в списке — приоритет: при конфликте побеждает группа выше.
/// </summary>
internal sealed class GroupsForm : Form
{
    private readonly Strings _strings;
    private readonly List<ProfileGroup> _targets;
    private readonly List<string> _profileNames;
    private readonly List<ProfileGroup> _copies;
    private readonly ListBox _selector = new() { Dock = DockStyle.Fill };
    private readonly TextBox _name = new() { Width = 230 };
    private readonly ComboBox _profile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly TextBox _programs = new()
    {
        Multiline = true,
        Width = 230,
        Height = 110,
        ScrollBars = ScrollBars.Vertical
    };
    private readonly Button _delete = new() { Width = 120, Height = 28 };
    private readonly Button _up = new() { Text = "↑", Width = 36, Height = 28 };
    private readonly Button _down = new() { Text = "↓", Width = 36, Height = 28 };
    private int _current = -1;
    private bool _updating;

    private string Caption(string key) => _strings.T(key);

    internal GroupsForm(List<ProfileGroup> groups, IReadOnlyList<CoolingProfile> profiles,
        IReadOnlyList<StaticPreset> presets, Strings strings)
    {
        _strings = strings;
        _targets = groups;
        _profileNames = profiles.Select(profile => profile.Name)
            .Concat(presets.Select(preset => preset.Name)).ToList();
        _copies = groups.Select(Clone).ToList();

        Text = Caption("groups.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(740, 440);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        Controls.Add(layout);

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        left.Controls.Add(_selector, 0, 0);

        var add = new Button { Text = Caption("common.add"), Width = 120, Height = 28 };
        _delete.Text = Caption("common.delete");
        var manage = new FlowLayoutPanel { Dock = DockStyle.Fill };
        manage.Controls.Add(add);
        manage.Controls.Add(_delete);
        manage.Controls.Add(_up);
        manage.Controls.Add(_down);
        left.Controls.Add(manage, 0, 1);
        layout.Controls.Add(left, 0, 0);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false
        };
        right.Controls.Add(Label(Caption("groups.name")));
        right.Controls.Add(_name);
        right.Controls.Add(Label(Caption("groups.mode")));
        right.Controls.Add(_profile);
        right.Controls.Add(Label(Caption("groups.programs")));
        right.Controls.Add(_programs);
        var hint = new Label
        {
            Text = Caption("groups.hint"),
            AutoSize = true,
            MaximumSize = new Size(280, 0),
            ForeColor = SystemColors.GrayText
        };
        right.Controls.Add(hint);
        layout.Controls.Add(right, 1, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 100, Height = 28 };
        var cancel = new Button { Text = Caption("common.cancel"), DialogResult = DialogResult.Cancel, Width = 100, Height = 28 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 1, 1);
        AcceptButton = ok;
        CancelButton = cancel;

        foreach (var name in _profileNames)
            _profile.Items.Add(name);
        foreach (var copy in _copies)
            _selector.Items.Add(DisplayText(copy));

        _selector.SelectedIndexChanged += (_, _) =>
        {
            if (!_updating)
                ShowGroup(_selector.SelectedIndex);
        };
        add.Click += (_, _) => AddGroup();
        _delete.Click += (_, _) => DeleteGroup();
        _up.Click += (_, _) => MoveGroup(-1);
        _down.Click += (_, _) => MoveGroup(1);
        ok.Click += (_, _) => CommitAndValidate();

        ShowGroup(_copies.Count > 0 ? 0 : -1);
        if (_selector.Items.Count > 0)
            _selector.SelectedIndex = 0;

        BackColor = UiTheme.Back;
        ForeColor = UiTheme.Ink;
        UiTheme.Paint(this);
        Shown += (_, _) => UiTheme.ApplyBackdrop(this);
    }

    private static Label Label(string text) => new() { Text = text, AutoSize = true };

    private static string DisplayText(ProfileGroup group) =>
        group.ProfileName is { Length: > 0 } profile ? $"{group.Name} → {profile}" : group.Name;

    private void ShowGroup(int index)
    {
        CommitCurrent();
        _current = index;
        var valid = index >= 0 && index < _copies.Count;
        _name.Enabled = _profile.Enabled = _programs.Enabled = valid;
        _delete.Enabled = valid;
        _up.Enabled = valid && index > 0;
        _down.Enabled = valid && index < _copies.Count - 1;
        if (!valid) return;

        var group = _copies[index];
        _name.Text = group.Name;
        _profile.SelectedItem = group.ProfileName;
        _programs.Lines = group.Programs?.ToArray() ?? [];
    }

    private void AddGroup()
    {
        CommitCurrent();
        var group = new ProfileGroup
        {
            Name = UniqueName(Caption("groups.newName")),
            ProfileName = _profileNames.FirstOrDefault() ?? ""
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
        if (_copies.Count > 0)
            _selector.SelectedIndex = Math.Min(removed, _copies.Count - 1);
        else
            ShowGroup(-1);
    }

    /// <summary>Меняет приоритет: смещает выбранную группу в списке.</summary>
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

    private string UniqueName(string baseName)
    {
        var names = new HashSet<string>(_copies.Select(group => group.Name),
            StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }

    private void CommitCurrent()
    {
        if (_current < 0 || _current >= _copies.Count) return;

        var group = _copies[_current];
        var name = _name.Text.Trim();
        if (name.Length > 0 && name != group.Name)
            group.Name = name;
        group.ProfileName = _profile.SelectedItem as string ?? "";
        group.Programs = _programs.Lines
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _updating = true;
        _selector.Items[_current] = DisplayText(group);
        _updating = false;
    }

    /// <summary>
    /// Фиксирует правки, выравнивает имена и оторванные привязки профилей,
    /// затем переносит итоговый список в настройки.
    /// </summary>
    private void CommitAndValidate()
    {
        CommitCurrent();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < _copies.Count; index++)
        {
            var name = _copies[index].Name.Trim();
            if (name.Length == 0)
                name = $"{Caption("groups.fallback")} {index + 1}";

            if (!used.Add(name))
            {
                var suffix = 2;
                string candidate;
                do
                {
                    candidate = $"{name} ({suffix++})";
                }
                while (!used.Add(candidate));
                name = candidate;
            }

            _copies[index].Name = name;
            if (!_profileNames.Contains(_copies[index].ProfileName))
                _copies[index].ProfileName = _profileNames.FirstOrDefault() ?? "";
        }

        _targets.Clear();
        _targets.AddRange(_copies);
    }

    private static ProfileGroup Clone(ProfileGroup source) => new()
    {
        Name = source.Name,
        ProfileName = source.ProfileName,
        Programs = new List<string>(source.Programs ?? [])
    };
}

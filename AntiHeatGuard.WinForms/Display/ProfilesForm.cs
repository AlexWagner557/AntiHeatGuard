namespace SysTempControl;

/// <summary>
/// Редактор режимов охлаждения. Правит копии профилей и только по OK
/// переносит изменения обратно в список настроек. Позволяет добавлять
/// свои режимы, переименовывать и удалять существующие (минимум один).
/// </summary>
internal sealed class ProfilesForm : Form
{
    private readonly Strings _strings;
    private readonly List<CoolingProfile> _targets;
    private readonly List<CoolingProfile> _copies;
    private readonly ComboBox _selector = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly TextBox _name = new() { Width = 140 };
    private readonly NumericUpDown _enterTemp = new();
    private readonly NumericUpDown _fullTemp = new();
    private readonly NumericUpDown _minPercent = new();
    private readonly NumericUpDown _maxPercent = new();
    private readonly NumericUpDown _baselinePercent = new();
    private readonly NumericUpDown _armSeconds = new();
    private readonly NumericUpDown _releaseSeconds = new();
    private readonly Button _delete = new() { Width = 120, Height = 28 };
    private int _current = -1;
    private bool _updating;

    private string Caption(string key) => _strings.T(key);

    internal ProfilesForm(List<CoolingProfile> profiles, Strings strings)
    {
        _strings = strings;
        _targets = profiles;
        _copies = profiles.Select(Clone).ToList();

        Text = Caption("profiles.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(520, 420);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 10,
            Padding = new Padding(10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        Controls.Add(layout);

        Configure(_enterTemp, 30, 95);
        Configure(_fullTemp, 45, 110);
        Configure(_minPercent, 0, 100);
        Configure(_maxPercent, 10, 100);
        Configure(_baselinePercent, 0, 100);
        Configure(_armSeconds, 0, 120);
        Configure(_releaseSeconds, 5, 600);

        AddRow(layout, 0, Caption("profiles.profile"), _selector);
        AddRow(layout, 1, Caption("profiles.name"), _name);
        AddRow(layout, 2, Caption("profiles.enterTemp"), _enterTemp);
        AddRow(layout, 3, Caption("profiles.fullTemp"), _fullTemp);
        AddRow(layout, 4, Caption("profiles.minPercent"), _minPercent);
        AddRow(layout, 5, Caption("profiles.maxPercent"), _maxPercent);
        AddRow(layout, 6, Caption("profiles.baseline"), _baselinePercent);
        AddRow(layout, 7, Caption("profiles.arm"), _armSeconds);
        AddRow(layout, 8, Caption("profiles.release"), _releaseSeconds);

        foreach (var copy in _copies)
            _selector.Items.Add(copy.Name);

        var add = new Button { Text = Caption("common.add"), Width = 120, Height = 28 };
        _delete.Text = Caption("common.delete");
        var manage = new FlowLayoutPanel { Dock = DockStyle.Fill };
        manage.Controls.Add(add);
        manage.Controls.Add(_delete);
        layout.Controls.Add(manage, 0, 9);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 100, Height = 28 };
        var cancel = new Button { Text = Caption("common.cancel"), DialogResult = DialogResult.Cancel, Width = 100, Height = 28 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 1, 9);
        AcceptButton = ok;
        CancelButton = cancel;

        _selector.SelectedIndexChanged += (_, _) =>
        {
            if (!_updating)
                ShowProfile(_selector.SelectedIndex);
        };
        add.Click += (_, _) => AddProfile();
        _delete.Click += (_, _) => DeleteProfile();
        ok.Click += (_, _) => CommitAndValidate();
        if (_selector.Items.Count > 0)
            _selector.SelectedIndex = 0;

        BackColor = UiTheme.Back;
        ForeColor = UiTheme.Ink;
        UiTheme.Paint(this);
        Shown += (_, _) => UiTheme.ApplyBackdrop(this);
    }

    private static void Configure(NumericUpDown input, int minimum, int maximum)
    {
        input.Minimum = minimum;
        input.Maximum = maximum;
        input.Width = 140;
    }

    private void AddRow(TableLayoutPanel layout, int row, string label, Control input)
    {
        var caption = new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(caption, 0, row);
        layout.Controls.Add(input, 1, row);
    }

    /// <summary>Добавляет новый режим как копию текущего и сразу выбирает его.</summary>
    private void AddProfile()
    {
        CommitCurrent();
        var copy = _current >= 0 && _current < _copies.Count
            ? Clone(_copies[_current])
            : Clone(_copies[0]);
        copy.Name = UniqueName(Caption("profiles.newName"));
        _copies.Add(copy);
        _updating = true;
        _selector.Items.Add(copy.Name);
        _updating = false;
        _selector.SelectedIndex = _copies.Count - 1;
    }

    /// <summary>Удаляет выбранный режим; последний оставшийся удалить нельзя.</summary>
    private void DeleteProfile()
    {
        if (_copies.Count <= 1 || _current < 0 || _current >= _copies.Count) return;

        var removed = _current;
        _copies.RemoveAt(removed);
        _updating = true;
        _selector.Items.RemoveAt(removed);
        _updating = false;
        _current = -1;
        _selector.SelectedIndex = Math.Min(removed, _copies.Count - 1);
    }

    private string UniqueName(string baseName)
    {
        var names = new HashSet<string>(_copies.Select(profile => profile.Name),
            StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }

    private void ShowProfile(int index)
    {
        CommitCurrent();
        _current = index;
        _delete.Enabled = _copies.Count > 1;
        if (index < 0 || index >= _copies.Count) return;

        var profile = _copies[index];
        _name.Text = profile.Name;
        _enterTemp.Value = Clamp(_enterTemp, profile.EnterTemp);
        _fullTemp.Value = Clamp(_fullTemp, profile.FullSpeedTemp);
        _minPercent.Value = Clamp(_minPercent, profile.MinPercent);
        _maxPercent.Value = Clamp(_maxPercent, profile.MaxPercent);
        _baselinePercent.Value = Clamp(_baselinePercent, profile.BaselinePercent);
        _armSeconds.Value = Clamp(_armSeconds, profile.ArmSeconds);
        _releaseSeconds.Value = Clamp(_releaseSeconds, profile.ReleaseSeconds);
    }

    private void CommitCurrent()
    {
        if (_current < 0 || _current >= _copies.Count) return;

        var profile = _copies[_current];
        var name = _name.Text.Trim();
        if (name.Length > 0 && name != profile.Name)
        {
            profile.Name = name;
            _updating = true;
            _selector.Items[_current] = name;
            _updating = false;
        }

        profile.EnterTemp = (float)_enterTemp.Value;
        profile.FullSpeedTemp = (float)_fullTemp.Value;
        profile.MinPercent = (float)_minPercent.Value;
        profile.MaxPercent = (float)_maxPercent.Value;
        profile.BaselinePercent = (float)_baselinePercent.Value;
        profile.ArmSeconds = (int)_armSeconds.Value;
        profile.ReleaseSeconds = (int)_releaseSeconds.Value;
    }

    /// <summary>
    /// Фиксирует правки, выравнивает противоречивые пары чисел и имена,
    /// затем переносит итоговый список (включая добавленные и удалённые) в настройки.
    /// </summary>
    private void CommitAndValidate()
    {
        CommitCurrent();
        foreach (var profile in _copies)
        {
            if (profile.FullSpeedTemp <= profile.EnterTemp)
                profile.FullSpeedTemp = profile.EnterTemp + 5;
            if (profile.MaxPercent < profile.MinPercent)
                profile.MaxPercent = profile.MinPercent;
            // Рампа не должна проседать ниже базовой скорости на входе в усиление.
            if (profile.MinPercent < profile.BaselinePercent)
                profile.MinPercent = profile.BaselinePercent;
        }

        ProfileLibrary.NormalizeNames(_copies);
        _targets.Clear();
        _targets.AddRange(_copies);
    }

    private static decimal Clamp(NumericUpDown input, float value)
    {
        var number = (decimal)value;
        return Math.Min(input.Maximum, Math.Max(input.Minimum, number));
    }

    private static CoolingProfile Clone(CoolingProfile source) => new()
    {
        Name = source.Name,
        EnterTemp = source.EnterTemp,
        FullSpeedTemp = source.FullSpeedTemp,
        MinPercent = source.MinPercent,
        MaxPercent = source.MaxPercent,
        BaselinePercent = source.BaselinePercent,
        ArmSeconds = source.ArmSeconds,
        ReleaseSeconds = source.ReleaseSeconds
    };
}

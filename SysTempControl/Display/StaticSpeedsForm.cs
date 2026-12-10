namespace SysTempControl;

/// <summary>
/// Настройка статических пресетов: для каждого пресета задаётся фиксированный
/// процент скорости каждого вентилятора. Правит копии и только по OK
/// переносит изменения в настройки.
/// </summary>
internal sealed class StaticSpeedsForm : Form
{
    private readonly Strings _strings;
    private readonly List<StaticPreset> _targets;
    private readonly List<StaticPreset> _copies;
    private readonly FanReading[] _fans;
    private readonly ComboBox _selector = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly NumericUpDown[] _inputs;
    private int _current = -1;

    private string Caption(string key) => _strings.T(key);

    internal StaticSpeedsForm(List<StaticPreset> presets, FanReading[] fans, Strings strings)
    {
        _strings = strings;
        _targets = presets;
        _copies = presets.Select(Clone).ToList();
        _fans = fans;
        _inputs = fans.Select(_ => new NumericUpDown { Minimum = 10, Maximum = 100, Width = 140 }).ToArray();

        Text = Caption("speeds.title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(470, 110 + _fans.Length * 30 + 44);

        var rows = 2 + _fans.Length;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = rows,
            Padding = new Padding(10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        Controls.Add(layout);

        AddRow(layout, 0, Caption("speeds.preset"), _selector);
        for (var index = 0; index < _fans.Length; index++)
            AddRow(layout, index + 1, fans[index].DisplayName, _inputs[index]);

        foreach (var copy in _copies)
            _selector.Items.Add(copy.Name);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 100, Height = 28 };
        var cancel = new Button { Text = Caption("common.cancel"), DialogResult = DialogResult.Cancel, Width = 100, Height = 28 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, rows - 1);
        layout.SetColumnSpan(buttons, 2);
        AcceptButton = ok;
        CancelButton = cancel;

        _selector.SelectedIndexChanged += (_, _) => ShowPreset(_selector.SelectedIndex);
        ok.Click += (_, _) => CommitAndValidate();
        if (_selector.Items.Count > 0)
            _selector.SelectedIndex = 0;

        BackColor = UiTheme.Back;
        ForeColor = UiTheme.Ink;
        UiTheme.Paint(this);
        Shown += (_, _) => UiTheme.ApplyBackdrop(this);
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

    private void ShowPreset(int index)
    {
        CommitCurrent();
        _current = index;
        if (index < 0 || index >= _copies.Count) return;

        var preset = _copies[index];
        for (var fan = 0; fan < _fans.Length; fan++)
        {
            var percent = preset.PerFan.TryGetValue(_fans[fan].Id, out var value)
                ? value
                : preset.DefaultPercent;
            _inputs[fan].Value = Math.Min(_inputs[fan].Maximum,
                Math.Max(_inputs[fan].Minimum, (decimal)percent));
        }
    }

    private void CommitCurrent()
    {
        if (_current < 0 || _current >= _copies.Count) return;

        var preset = _copies[_current];
        preset.PerFan ??= new Dictionary<string, float>();
        for (var fan = 0; fan < _fans.Length; fan++)
            preset.PerFan[_fans[fan].Id] = (float)_inputs[fan].Value;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        _targets.Clear();
        _targets.AddRange(_copies);
    }

    private static StaticPreset Clone(StaticPreset source) => new()
    {
        Name = source.Name,
        DefaultPercent = source.DefaultPercent,
        PerFan = new Dictionary<string, float>(source.PerFan ?? [])
    };
}

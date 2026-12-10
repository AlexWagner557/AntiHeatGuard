namespace SysTempControl;

/// <summary>
/// Маленький диалог ввода одного числа (минуты, градусы и т.п.).
/// Возвращает значение только по OK; по Отмене — null.
/// </summary>
internal sealed class NumberInputForm : Form
{
    private readonly NumericUpDown _input;

    private NumberInputForm(string title, string label, decimal value,
        decimal minimum, decimal maximum, string cancelText)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ClientSize = new Size(340, 96);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
        Controls.Add(layout);

        var caption = new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(caption, 0, 0);

        _input = new NumericUpDown
        {
            Minimum = minimum,
            Maximum = maximum,
            Value = decimal.Clamp(value, minimum, maximum),
            Width = 110,
            Anchor = AnchorStyles.Left
        };
        layout.Controls.Add(_input, 1, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 100, Height = 28 };
        var cancel = new Button { Text = cancelText, DialogResult = DialogResult.Cancel, Width = 100, Height = 28 };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 1);
        layout.SetColumnSpan(buttons, 2);
        AcceptButton = ok;
        CancelButton = cancel;

        BackColor = UiTheme.Back;
        ForeColor = UiTheme.Ink;
        UiTheme.Paint(this);
        Shown += (_, _) => UiTheme.ApplyBackdrop(this);
    }

    /// <summary>Спрашивает число у пользователя; null — отмена.</summary>
    internal static decimal? Ask(string title, string label, decimal value,
        decimal minimum, decimal maximum, string cancelText)
    {
        using var form = new NumberInputForm(title, label, value, minimum, maximum, cancelText);
        return form.ShowDialog() == DialogResult.OK ? form._input.Value : null;
    }
}

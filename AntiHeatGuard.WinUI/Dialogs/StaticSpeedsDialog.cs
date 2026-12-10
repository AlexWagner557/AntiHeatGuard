using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Настройка фиксированного процента каждого вентилятора для четырёх статических пресетов.</summary>
internal sealed class StaticSpeedsDialog : ContentDialog
{
    private readonly List<StaticPreset> _copies;
    private readonly FanReading[] _fans;
    private readonly ComboBox _selector = new() { MinWidth = 240 };
    private readonly NumberBox[] _inputs;
    private int _current = -1;
    private bool _updating;

    internal List<StaticPreset>? Result { get; private set; }

    internal StaticSpeedsDialog(IReadOnlyList<StaticPreset> presets, IReadOnlyList<FanReading> fans)
    {
        _copies = presets.Select(Clone).ToList();
        _fans = fans.ToArray();
        _inputs = _fans.Select(_ => new NumberBox
        {
            Minimum = 10,
            Maximum = 100,
            MinWidth = 240,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
        }).ToArray();

        Title = "Фиксированные скорости";
        PrimaryButtonText = "Сохранить";
        CloseButtonText = "Отмена";
        DefaultButton = ContentDialogButton.Primary;
        MinWidth = 680;

        var content = new StackPanel { Spacing = 14, MinWidth = 570 };
        content.Children.Add(new TextBlock
        {
            Text = "Выбранная скорость держится постоянно и не зависит от температуры.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        AddRow(content, "Пресет", _selector);
        for (var index = 0; index < _fans.Length; index++)
            AddRow(content, _fans[index].DisplayName, _inputs[index]);

        foreach (var preset in _copies) _selector.Items.Add(preset.Name);
        _selector.SelectionChanged += (_, _) => ShowPreset(_selector.SelectedIndex);
        PrimaryButtonClick += (_, _) => CommitAndValidate();
        Content = new ScrollViewer { Content = content, MaxHeight = 560 };
        if (_selector.Items.Count > 0) _selector.SelectedIndex = 0;
    }

    private void ShowPreset(int index)
    {
        CommitCurrent();
        _current = index;
        if (index < 0 || index >= _copies.Count) return;
        _updating = true;
        var preset = _copies[index];
        for (var fan = 0; fan < _fans.Length; fan++)
        {
            var percent = preset.PerFan.TryGetValue(_fans[fan].Id, out var value)
                ? value : preset.DefaultPercent;
            _inputs[fan].Value = Math.Clamp(percent, 10, 100);
        }
        _updating = false;
    }

    private void CommitCurrent()
    {
        if (_updating || _current < 0 || _current >= _copies.Count) return;
        var preset = _copies[_current];
        preset.PerFan ??= new Dictionary<string, float>();
        for (var fan = 0; fan < _fans.Length; fan++)
        {
            if (!double.IsNaN(_inputs[fan].Value))
                preset.PerFan[_fans[fan].Id] = (float)_inputs[fan].Value;
        }
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        Result = _copies.Select(Clone).ToList();
    }

    private static void AddRow(StackPanel panel, string label, FrameworkElement editor)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 18, 0)
        });
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);
        panel.Children.Add(grid);
    }

    private static StaticPreset Clone(StaticPreset source) => new()
    {
        Name = source.Name,
        DefaultPercent = source.DefaultPercent,
        PerFan = new Dictionary<string, float>(source.PerFan ?? [])
    };
}

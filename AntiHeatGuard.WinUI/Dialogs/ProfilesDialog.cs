using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Редактор динамических профилей; оригинальные настройки меняются только после сохранения.</summary>
internal sealed class ProfilesDialog : ContentDialog
{
    private readonly List<CoolingProfile> _copies;
    private readonly ComboBox _selector = new() { MinWidth = 240 };
    private readonly TextBox _name = new() { MinWidth = 240 };
    private readonly NumberBox _enterTemp = Number(30, 95);
    private readonly NumberBox _fullTemp = Number(45, 110);
    private readonly NumberBox _minPercent = Number(0, 100);
    private readonly NumberBox _maxPercent = Number(10, 100);
    private readonly NumberBox _baselinePercent = Number(0, 100);
    private readonly NumberBox _armSeconds = Number(0, 120);
    private readonly NumberBox _releaseSeconds = Number(5, 600);
    private readonly Button _delete = new() { Content = "Удалить", MinWidth = 110 };
    private int _current = -1;
    private bool _updating;

    internal List<CoolingProfile>? Result { get; private set; }

    internal ProfilesDialog(IReadOnlyList<CoolingProfile> profiles)
    {
        _copies = profiles.Select(Clone).ToList();
        if (_copies.Count == 0) _copies = ProfileLibrary.Defaults();

        Title = "Динамические профили";
        PrimaryButtonText = "Сохранить";
        CloseButtonText = "Отмена";
        DefaultButton = ContentDialogButton.Primary;
        MinWidth = 680;
        MaxHeight = 760;

        var content = new StackPanel { Spacing = 14, MinWidth = 570 };
        content.Children.Add(new TextBlock
        {
            Text = "Пороги, скорость и задержки применяются ко всем управляемым вентиляторам.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        AddRow(content, "Профиль", _selector);
        AddRow(content, "Название", _name);
        AddRow(content, "Начать усиление, °C", _enterTemp);
        AddRow(content, "Полная скорость при, °C", _fullTemp);
        AddRow(content, "Скорость на пороге, %", _minPercent);
        AddRow(content, "Максимальная скорость, %", _maxPercent);
        AddRow(content, "Базовая скорость в покое, %", _baselinePercent);
        AddRow(content, "Задержка включения, с", _armSeconds);
        AddRow(content, "Удержание после охлаждения, с", _releaseSeconds);

        var manage = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var add = new Button { Content = "Добавить копию", MinWidth = 150 };
        add.Click += (_, _) => AddProfile();
        _delete.Click += (_, _) => DeleteProfile();
        manage.Children.Add(add);
        manage.Children.Add(_delete);
        content.Children.Add(manage);
        Content = new ScrollViewer { Content = content, MaxHeight = 620 };

        foreach (var profile in _copies) _selector.Items.Add(profile.Name);
        _selector.SelectionChanged += (_, _) =>
        {
            if (!_updating) ShowProfile(_selector.SelectedIndex);
        };
        PrimaryButtonClick += (_, _) => CommitAndValidate();
        _selector.SelectedIndex = 0;
    }

    private void AddProfile()
    {
        CommitCurrent();
        var copy = _current >= 0 && _current < _copies.Count
            ? Clone(_copies[_current]) : Clone(_copies[0]);
        copy.Name = UniqueName("Новый режим");
        _copies.Add(copy);
        _updating = true;
        _selector.Items.Add(copy.Name);
        _updating = false;
        _selector.SelectedIndex = _copies.Count - 1;
    }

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
        _delete.IsEnabled = _copies.Count > 1;
    }

    private void ShowProfile(int index)
    {
        CommitCurrent();
        _current = index;
        _delete.IsEnabled = _copies.Count > 1;
        if (index < 0 || index >= _copies.Count) return;
        var profile = _copies[index];
        _updating = true;
        _name.Text = profile.Name;
        _enterTemp.Value = profile.EnterTemp;
        _fullTemp.Value = profile.FullSpeedTemp;
        _minPercent.Value = profile.MinPercent;
        _maxPercent.Value = profile.MaxPercent;
        _baselinePercent.Value = profile.BaselinePercent;
        _armSeconds.Value = profile.ArmSeconds;
        _releaseSeconds.Value = profile.ReleaseSeconds;
        _updating = false;
    }

    private void CommitCurrent()
    {
        if (_updating || _current < 0 || _current >= _copies.Count) return;
        var profile = _copies[_current];
        var name = _name.Text.Trim();
        if (name.Length > 0) profile.Name = name;
        profile.EnterTemp = Value(_enterTemp, profile.EnterTemp);
        profile.FullSpeedTemp = Value(_fullTemp, profile.FullSpeedTemp);
        profile.MinPercent = Value(_minPercent, profile.MinPercent);
        profile.MaxPercent = Value(_maxPercent, profile.MaxPercent);
        profile.BaselinePercent = Value(_baselinePercent, profile.BaselinePercent);
        profile.ArmSeconds = (int)Value(_armSeconds, profile.ArmSeconds);
        profile.ReleaseSeconds = (int)Value(_releaseSeconds, profile.ReleaseSeconds);

        _updating = true;
        _selector.Items[_current] = profile.Name;
        _updating = false;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        foreach (var profile in _copies)
        {
            if (profile.FullSpeedTemp <= profile.EnterTemp)
                profile.FullSpeedTemp = profile.EnterTemp + 5;
            if (profile.MaxPercent < profile.MinPercent)
                profile.MaxPercent = profile.MinPercent;
            if (profile.MinPercent < profile.BaselinePercent)
                profile.MinPercent = profile.BaselinePercent;
        }
        ProfileLibrary.NormalizeNames(_copies);
        Result = _copies.Select(Clone).ToList();
    }

    private string UniqueName(string baseName)
    {
        var names = new HashSet<string>(_copies.Select(profile => profile.Name), StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }

    private static NumberBox Number(double minimum, double maximum) => new()
    {
        Minimum = minimum,
        Maximum = maximum,
        MinWidth = 240,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
    };

    private static float Value(NumberBox input, float fallback) =>
        double.IsNaN(input.Value) ? fallback : (float)input.Value;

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

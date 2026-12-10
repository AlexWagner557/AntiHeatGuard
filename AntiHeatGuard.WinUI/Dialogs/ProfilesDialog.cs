using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Отображение ProfilesEditorState; правила редактирования находятся в Core.</summary>
internal sealed class ProfilesDialog : ContentDialog
{
    private readonly ProfilesEditorState _state;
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
    private bool _updating;

    internal List<CoolingProfile>? Result { get; private set; }

    internal ProfilesDialog(IReadOnlyList<CoolingProfile> profiles)
    {
        _state = new ProfilesEditorState(profiles);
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

        foreach (var profile in _state.Items) _selector.Items.Add(profile.Name);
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
        var copy = _state.AddCopy();
        _updating = true;
        _selector.Items.Add(copy.Name);
        _selector.SelectedIndex = _state.CurrentIndex;
        _updating = false;
        LoadCurrent();
    }

    private void DeleteProfile()
    {
        if (_state.Items.Count <= 1 || _state.Current is null) return;
        var removed = _state.CurrentIndex;
        _state.DeleteCurrent();
        _updating = true;
        _selector.Items.RemoveAt(removed);
        _selector.SelectedIndex = _state.CurrentIndex;
        _updating = false;
        LoadCurrent();
    }

    private void ShowProfile(int index)
    {
        CommitCurrent();
        _state.CurrentIndex = index;
        LoadCurrent();
    }

    private void LoadCurrent()
    {
        _delete.IsEnabled = _state.Items.Count > 1;
        var profile = _state.Current;
        if (profile is null) return;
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
        if (_updating || _state.Current is not { } profile) return;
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
        _selector.Items[_state.CurrentIndex] = profile.Name;
        _updating = false;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        Result = _state.Complete();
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
}

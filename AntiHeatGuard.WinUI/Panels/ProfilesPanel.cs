using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using SysTempControl;
using Windows.Foundation;

namespace AntiHeatGuard.WinUI;

/// <summary>Отображение ProfilesEditorState; правила редактирования находятся в Core.</summary>
internal sealed class ProfilesPanel : UserControl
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
    private readonly NumberBox _dropConfirmSeconds = Number(0, 120);
    private readonly NumberBox _releaseSeconds = Number(0, 600);
    private readonly NumberBox _rampUpSeconds = Number(0, 600);
    private readonly NumberBox _rampDownSeconds = Number(0, 600);
    private readonly ToggleSwitch _cpuBoost = BoostToggle();
    private readonly ToggleSwitch _gpuBoost = BoostToggle();
    private readonly ComboBox _curve = new() { Width = 300, MinWidth = 300 };
    private readonly Polyline _curvePreview = new() { StrokeThickness = 2, Width = 260, Height = 130 };
    private readonly Button _delete = new() { Content = Loc.T("common.delete"), MinWidth = 110 };
    private bool _updating;

    internal event Action<IReadOnlyList<CoolingProfile>>? Saved;
    internal event Action? Cancelled;

    internal ProfilesPanel(IReadOnlyList<CoolingProfile> profiles, Action close)
    {
        _state = new ProfilesEditorState(profiles);

        _curvePreview.Stroke = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        foreach (var name in EasingFunctions.Names) _curve.Items.Add(name);
        _curve.SelectionChanged += (_, _) => DrawCurve(_curve.SelectedItem as string);

        var content = new StackPanel { Spacing = 14 };
        content.Children.Add(new TextBlock
        {
            Text = Loc.T("profiles.intro"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        AddRow(content, Loc.T("profiles.profile"), _selector);
        AddRow(content, Loc.T("profiles.name"), _name);
        AddRow(content, Loc.T("profiles.cpuBoost"), _cpuBoost);
        AddRow(content, Loc.T("profiles.gpuBoost"), _gpuBoost);
        AddRow(content, Loc.T("profiles.startBoost"), _enterTemp);
        AddRow(content, Loc.T("profiles.fullSpeedAt"), _fullTemp);
        AddRow(content, Loc.T("profiles.speedAtThreshold"), _minPercent);
        AddRow(content, Loc.T("profiles.maximumSpeed"), _maxPercent);
        AddRow(content, Loc.T("profiles.baselineIdle"), _baselinePercent);
        AddRow(content, Loc.T("profiles.heatConfirm"), _armSeconds);
        AddRow(content, Loc.T("profiles.dropConfirm"), _dropConfirmSeconds);
        AddRow(content, Loc.T("profiles.holdAfterDrop"), _releaseSeconds);
        AddRow(content, Loc.T("profiles.rampUp"), _rampUpSeconds);
        AddRow(content, Loc.T("profiles.rampDown"), _rampDownSeconds);
        AddRow(content, Loc.T("profiles.easingCurve"), _curve);

        content.Children.Add(new TextBlock
        {
            Text = Loc.T("profiles.graphHint"),
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });
        content.Children.Add(new Border
        {
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _curvePreview
        });

        var manage = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var add = new Button { Content = Loc.T("profiles.addCopy"), MinWidth = 150 };
        add.Click += (_, _) => AddProfile();
        _delete.Click += (_, _) => DeleteProfile();
        manage.Children.Add(add);
        manage.Children.Add(_delete);
        content.Children.Add(manage);
        Content = new SidePanel(Loc.T("ui.dynamicProfiles"), content, Loc.T("common.save"),
            CommitAndValidate, () => { Cancelled?.Invoke(); close(); });

        foreach (var profile in _state.Items) _selector.Items.Add(profile.Name);
        _selector.SelectionChanged += (_, _) =>
        {
            if (!_updating) ShowProfile(_selector.SelectedIndex);
        };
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
        _cpuBoost.IsOn = profile.CpuBoostEnabled;
        _gpuBoost.IsOn = profile.GpuBoostEnabled;
        _enterTemp.Value = profile.EnterTemp;
        _fullTemp.Value = profile.FullSpeedTemp;
        _minPercent.Value = profile.MinPercent;
        _maxPercent.Value = profile.MaxPercent;
        _baselinePercent.Value = profile.BaselinePercent;
        _armSeconds.Value = profile.ArmSeconds;
        _dropConfirmSeconds.Value = profile.DropConfirmSeconds;
        _releaseSeconds.Value = profile.ReleaseSeconds;
        _rampUpSeconds.Value = profile.RampUpSeconds;
        _rampDownSeconds.Value = profile.RampDownSeconds;
        _curve.SelectedItem = EasingFunctions.Normalize(profile.EasingCurve);
        DrawCurve(_curve.SelectedItem as string);
        _updating = false;
    }

    private void CommitCurrent()
    {
        if (_updating || _state.Current is not { } profile) return;
        var name = _name.Text.Trim();
        if (name.Length > 0) profile.Name = name;
        profile.CpuBoostEnabled = _cpuBoost.IsOn;
        profile.GpuBoostEnabled = _gpuBoost.IsOn;
        profile.EnterTemp = Value(_enterTemp, profile.EnterTemp);
        profile.FullSpeedTemp = Value(_fullTemp, profile.FullSpeedTemp);
        profile.MinPercent = Value(_minPercent, profile.MinPercent);
        profile.MaxPercent = Value(_maxPercent, profile.MaxPercent);
        profile.BaselinePercent = Value(_baselinePercent, profile.BaselinePercent);
        profile.ArmSeconds = (int)Value(_armSeconds, profile.ArmSeconds);
        profile.DropConfirmSeconds = (int)Value(_dropConfirmSeconds, profile.DropConfirmSeconds);
        profile.ReleaseSeconds = (int)Value(_releaseSeconds, profile.ReleaseSeconds);
        profile.RampUpSeconds = (int)Value(_rampUpSeconds, profile.RampUpSeconds);
        profile.RampDownSeconds = (int)Value(_rampDownSeconds, profile.RampDownSeconds);
        profile.EasingCurve = EasingFunctions.Normalize(_curve.SelectedItem as string);

        _updating = true;
        _selector.Items[_state.CurrentIndex] = profile.Name;
        _updating = false;
    }

    private void CommitAndValidate()
    {
        CommitCurrent();
        if (_state.Complete() is { } profiles) Saved?.Invoke(profiles);
    }

    private void DrawCurve(string? name)
    {
        _curvePreview.Points.Clear();
        for (var index = 0; index <= 60; index++)
        {
            var progress = index / 60d;
            var value = EasingFunctions.Evaluate(name, progress);
            _curvePreview.Points.Add(new Point(10 + progress * 240, 110 - value * 80));
        }
    }

    private static NumberBox Number(double minimum, double maximum) => new()
    {
        Minimum = minimum,
        Maximum = maximum,
        MinWidth = 240,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact
    };

    private static ToggleSwitch BoostToggle() => new()
    {
        OnContent = Loc.T("common.enabled"),
        OffContent = Loc.T("common.disabled"),
        MinWidth = 240,
        HorizontalAlignment = HorizontalAlignment.Right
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

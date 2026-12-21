using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SysTempControl;

namespace AntiHeatGuard.WinUI;

/// <summary>Attached-локализация XAML из внешних JSON без пересоздания окна.</summary>
public static class Loc
{
    private static Strings _strings = Strings.Load(Strings.DefaultCode);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, object> Targets = new();

    internal static Strings Current => _strings;
    internal static string T(string key) => _strings.T(key);
    internal static string T(string key, params object[] args) => _strings.T(key, args);
    internal static string ModeName(string name) => _strings.ModeName(name);

    internal static void SetStrings(Strings strings)
    {
        _strings = strings;
        Refresh();
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Loc), new PropertyMetadata(null, Changed));
    public static readonly DependencyProperty ContentProperty = DependencyProperty.RegisterAttached(
        "Content", typeof(string), typeof(Loc), new PropertyMetadata(null, Changed));
    public static readonly DependencyProperty OnContentProperty = DependencyProperty.RegisterAttached(
        "OnContent", typeof(string), typeof(Loc), new PropertyMetadata(null, Changed));
    public static readonly DependencyProperty OffContentProperty = DependencyProperty.RegisterAttached(
        "OffContent", typeof(string), typeof(Loc), new PropertyMetadata(null, Changed));

    public static string? GetText(DependencyObject target) => (string?)target.GetValue(TextProperty);
    public static void SetText(DependencyObject target, string? value) => target.SetValue(TextProperty, value);
    public static string? GetContent(DependencyObject target) => (string?)target.GetValue(ContentProperty);
    public static void SetContent(DependencyObject target, string? value) => target.SetValue(ContentProperty, value);
    public static string? GetOnContent(DependencyObject target) => (string?)target.GetValue(OnContentProperty);
    public static void SetOnContent(DependencyObject target, string? value) => target.SetValue(OnContentProperty, value);
    public static string? GetOffContent(DependencyObject target) => (string?)target.GetValue(OffContentProperty);
    public static void SetOffContent(DependencyObject target, string? value) => target.SetValue(OffContentProperty, value);

    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        Targets.GetOrCreateValue(target);
        Apply(target, args.Property, args.NewValue as string);
    }

    private static void Refresh()
    {
        foreach (var (target, _) in Targets)
        {
            Apply(target, TextProperty, GetText(target));
            Apply(target, ContentProperty, GetContent(target));
            Apply(target, OnContentProperty, GetOnContent(target));
            Apply(target, OffContentProperty, GetOffContent(target));
        }
    }

    private static void Apply(DependencyObject target, DependencyProperty property, string? key)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (property == TextProperty && target is TextBlock text) text.Text = T(key);
        else if (property == ContentProperty && target is ContentControl content) content.Content = T(key);
        else if (property == OnContentProperty && target is ToggleSwitch on) on.OnContent = T(key);
        else if (property == OffContentProperty && target is ToggleSwitch off) off.OffContent = T(key);
    }
}

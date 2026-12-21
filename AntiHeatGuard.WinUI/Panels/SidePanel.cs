using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AntiHeatGuard.WinUI;

/// <summary>Общий каркас редактора, подтверждения или сообщения внутри окна настроек.</summary>
internal sealed class SidePanel : UserControl
{
    internal SidePanel(string title, UIElement body, string? primaryText,
        Action? primaryAction, Action closeAction, string? closeText = null)
    {
        var root = new Grid { Padding = new Thickness(28, 24, 28, 24), RowSpacing = 20 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 26,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });
        var close = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 14 },
            Width = 40,
            Height = 36,
            VerticalAlignment = VerticalAlignment.Top
        };
        ToolTipService.SetToolTip(close, Loc.T("common.close"));
        close.Click += (_, _) => closeAction();
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        root.Children.Add(header);

        var scroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 12
        };
        if (primaryText is not null)
        {
            var primary = new Button
            {
                Content = primaryText,
                Style = (Style)Application.Current.Resources["AccentButtonStyle"],
                MinWidth = 150,
                MinHeight = 40,
                Padding = new Thickness(22, 9, 22, 9)
            };
            primary.Click += (_, _) => primaryAction?.Invoke();
            buttons.Children.Add(primary);
        }
        var cancel = new Button
        {
            Content = closeText ?? Loc.T("common.cancel"),
            MinWidth = 120,
            MinHeight = 40,
            Padding = new Thickness(22, 9, 22, 9)
        };
        cancel.Click += (_, _) => closeAction();
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 2);
        root.Children.Add(buttons);
        Content = root;
    }

    internal static SidePanel Message(string title, string message, string? primaryText,
        Action? primaryAction, Action closeAction, string? closeText = null) =>
        new(title, new TextBlock
        {
            Text = message,
            FontSize = 16,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        }, primaryText, primaryAction, closeAction, closeText);
}

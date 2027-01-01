namespace SysTempControl;

internal sealed class WidgetPresenter(
    AppSettings settings, Func<IReadOnlyList<IDisplayRow>> getRows, Action savePosition) : IDisposable
{
    private WidgetForm? _widget;

    internal void Show()
    {
        if (_widget is not null) return;
        var point = new Point(settings.WidgetLeft, settings.WidgetTop);
        var widget = new WidgetForm(getRows, point, SavePosition, settings.WidgetStyle);
        try
        {
            _widget = widget;
            widget.FormClosed += (_, _) => _widget = null;
            widget.Show();
            SetTopMost();
        }
        catch
        {
            _widget = null;
            widget.Dispose();
            throw;
        }
    }

    internal void Hide()
    {
        var widget = _widget;
        _widget = null;
        if (widget is not null)
        {
            widget.Close();
            if (!widget.IsDisposed)
                widget.Dispose();
        }
    }

    internal void SetStyle() => _widget?.ApplyStyle(settings.WidgetStyle);

    internal void SetTopMost()
    {
        if (_widget is null) return;
        if (settings.WidgetTopMost)
        {
            _widget.TopMost = true;
            _widget.EnsureTopMost();
        }
        else
        {
            _widget.SendToDesktopLevel();
        }
    }

    internal void Refresh() => _widget?.RefreshData();

    private void SavePosition(Point location)
    {
        if (settings.WidgetLeft == location.X && settings.WidgetTop == location.Y) return;
        settings.WidgetLeft = location.X;
        settings.WidgetTop = location.Y;
        savePosition();
    }

    public void Dispose() => Hide();
}

namespace SysTempControl;

/// <summary>Окно виджета, владеющее разметкой, отрисовкой и перетаскиванием.</summary>
public sealed class WidgetForm : Form
{
    private readonly Func<IReadOnlyList<IDisplayRow>> _getRows;
    private readonly Action<Point> _onMoved;
    private readonly WidgetRenderer _renderer = new();
    private CompactWidgetLayout? _compactLayout;
    private Size _regionSize;
    private (IDisplayRow Row, float? Value)[]? _lastFrame;
    private bool _dragging;
    private bool _displayChanged;
    private Point _dragOffset;

    public bool Compact { get; private set; }
    public bool CompactHorizontal { get; private set; } = true;

    public WidgetForm(Func<IReadOnlyList<IDisplayRow>> getRows, Point? startLocation, Action<Point> onMoved)
        : this(getRows, startLocation, onMoved, "Full")
    {
    }

    internal WidgetForm(Func<IReadOnlyList<IDisplayRow>> getRows, Point? startLocation,
        Action<Point> onMoved, string initialStyle)
    {
        _getRows = getRows;
        _onMoved = onMoved;

        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint, true);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(22, 22, 26);
        Opacity = 0.93;

        ApplyStyle(initialStyle);
        var primary = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = WidgetWindow.ResolveLocation(startLocation, Size, primary, Screen.AllScreens.Select(s => s.WorkingArea));
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= WidgetWindow.NoActivate;
            return parameters;
        }
    }

    public void ApplyStyle(string style)
    {
        var layout = WidgetViewModel.ParseLayout(style);
        Compact = layout != WidgetLayout.Full;
        CompactHorizontal = layout == WidgetLayout.CompactHorizontal;
        Relayout();
    }

    public void Relayout()
    {
        _compactLayout = null;
        _lastFrame = null;
        RefreshData();
    }

    public void RefreshData()
    {
        var rows = _getRows();
        if (!FrameChanged(rows)) return;

        var size = Compact ? GetCompactLayout(rows).Size : WidgetRenderer.FullSize(rows.Count);
        if (ClientSize != size)
            ClientSize = size;
        if (_regionSize != size || Region is null)
        {
            _regionSize = size;
            using var path = RoundedRectanglePath.Create(new Rectangle(Point.Empty, size), 14);
            Region = new Region(path);
        }

        Invalidate();
    }

    private bool FrameChanged(IReadOnlyList<IDisplayRow> rows)
    {
        var changed = _lastFrame is null || _lastFrame.Length != rows.Count;
        if (changed)
            _lastFrame = new (IDisplayRow, float?)[rows.Count];
        var frame = _lastFrame!;
        for (var index = 0; index < rows.Count; index++)
        {
            var value = (rows[index], rows[index].Value);
            changed |= !frame[index].Equals(value);
            frame[index] = value;
        }
        return changed;
    }

    public void EnsureTopMost() => WidgetWindow.SetOrder(this, topMost: true);

    public void SendToDesktopLevel()
    {
        TopMost = false;
        WidgetWindow.SetOrder(this, topMost: false);
    }

    protected override void WndProc(ref Message m)
    {
        const int wmDisplayChange = 0x007E;
        const int wmSettingChange = 0x001A;
        const int setWorkArea = 0x002F;
        base.WndProc(ref m);
        if (m.Msg != wmDisplayChange && !(m.Msg == wmSettingChange && m.WParam == setWorkArea)) return;
        if (_displayChanged || !Visible || !IsHandleCreated) return;

        _displayChanged = true;
        BeginInvoke(RestoreAfterDisplayChange);
    }

    private void RestoreAfterDisplayChange()
    {
        if (!_displayChanged || _dragging || IsDisposed) return;
        _displayChanged = false;
        if (!Visible) return;
        var work = Screen.FromRectangle(Bounds).WorkingArea;
        if (work.Width <= 0 || work.Height <= 0) return;
        Location = WidgetWindow.ResolveLocation(Location, Size, work, [work]);
        _onMoved(Location);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (_getRows is not null)
            Relayout();
    }

    private CompactWidgetLayout GetCompactLayout(IReadOnlyList<IDisplayRow> rows)
    {
        if (_compactLayout is not null && _compactLayout.Matches(rows))
            return _compactLayout;

        using var graphics = CreateGraphics();
        return _compactLayout = _renderer.MeasureCompact(graphics, rows, CompactHorizontal);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var rows = _getRows();
        if (Compact)
            _renderer.PaintCompact(e.Graphics, rows, GetCompactLayout(rows));
        else
            _renderer.PaintFull(e.Graphics, rows, ClientSize.Width);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        _dragOffset = e.Location;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging)
            Location = new Point(Left + e.X - _dragOffset.X, Top + e.Y - _dragOffset.Y);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragging && e.Button == MouseButtons.Left)
        {
            _dragging = false;
            Capture = false;
            _onMoved(Location);
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _dragging = false;
            RestoreAfterDisplayChange();
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _renderer.Dispose();
        base.Dispose(disposing);
    }
}

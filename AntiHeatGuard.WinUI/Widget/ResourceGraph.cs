using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using SysTempControl;
using Windows.Foundation;
using Windows.UI;

namespace AntiHeatGuard.WinUI;

public sealed class ResourceGraph : Grid
{
    private readonly Polygon _area = new();
    private readonly Polyline _load = new() { StrokeThickness = 1.2 };
    private readonly Polyline _upload = new() { StrokeThickness = 1 };
    private ResourceReading? _reading;

    public ResourceGraph()
    {
        Children.Add(_area);
        Children.Add(_load);
        Children.Add(_upload);
        SizeChanged += (_, _) => Draw();
        Loaded += (_, _) => Bind();
        DataContextChanged += (_, _) => { if (IsLoaded) Bind(); };
        Unloaded += (_, _) => Unbind();
    }

    private void Unbind()
    {
        if (_reading is not null) _reading.HistoryChanged -= Draw;
        _reading = null;
    }

    private void Bind()
    {
        Unbind();
        _reading = (DataContext as WidgetRowViewModel)?.Resource;
        if (_reading is null) return;
        var color = _reading.Kind switch
        {
            ResourceKind.Cpu => Color.FromArgb(255, 36, 196, 232),
            ResourceKind.Memory => Color.FromArgb(255, 89, 150, 255),
            ResourceKind.Disk => Color.FromArgb(255, 154, 207, 86),
            ResourceKind.Network => Color.FromArgb(255, 241, 113, 163),
            _ => Color.FromArgb(255, 213, 113, 242)
        };
        _load.Stroke = new SolidColorBrush(color);
        _area.Fill = new SolidColorBrush(Color.FromArgb(48, color.R, color.G, color.B));
        _upload.Stroke = new SolidColorBrush(Color.FromArgb(255, 255, 195, 111));
        _reading.HistoryChanged += Draw;
        Draw();
    }

    private void Draw()
    {
        if (_reading is null || ActualWidth < 2 || ActualHeight < 2) return;
        var max = _reading.Kind == ResourceKind.Network
            ? Math.Max(1, Math.Max(_reading.History.Max() ?? 0, _reading.UploadHistory.Max() ?? 0))
            : 100;
        Plot(_reading.History, _load, max, _area);
        Plot(_reading.UploadHistory, _upload, max);
    }

    private void Plot(IReadOnlyList<double?> samples, Polyline line, double max, Polygon? area = null)
    {
        if (samples.Count == 0) { line.Points.Clear(); return; }
        var points = new PointCollection();
        var fill = area is null ? null : new PointCollection();
        var bottom = ActualHeight - 1;
        var step = (ActualWidth - 2) / (ResourceReading.HistoryLength - 1);
        var first = 1 + (ResourceReading.HistoryLength - samples.Count) * step;
        fill?.Add(new Point(first, bottom));
        for (int i = 0; i < samples.Count; i++)
        {
            var fraction = Math.Clamp((samples[i] ?? 0) / max, 0, 1);
            var point = new Point(first + step * i, bottom - (bottom - 1) * fraction);
            points.Add(point);
            fill?.Add(point);
        }
        line.Points = points;
        if (area is null || fill is null) return;
        fill.Add(new Point(ActualWidth - 1, bottom));
        area.Points = fill;
    }
}

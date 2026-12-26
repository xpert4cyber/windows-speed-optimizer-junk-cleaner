using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Wsoc.App.Controls;

public partial class SparklineChart : System.Windows.Controls.UserControl
{
    private readonly List<double> _points = new();
    private const int MaxPoints = 36;

    public string StrokeHex { get; set; } = "#38BDF8";
    public string FillHex { get; set; } = "#2638BDF8";

    public SparklineChart()
    {
        InitializeComponent();
    }

    public void PushValue(double percent)
    {
        _points.Add(Math.Clamp(percent, 0, 100));
        while (_points.Count > MaxPoints) _points.RemoveAt(0);
        Redraw();
    }

    public void SeedValues(IEnumerable<double> values)
    {
        _points.Clear();
        foreach (var v in values) _points.Add(Math.Clamp(v, 0, 100));
        Redraw();
    }

    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        ChartCanvas.Children.Clear();
        var w = ChartCanvas.ActualWidth;
        var h = ChartCanvas.ActualHeight;
        if (w < 10 || h < 10) return;

        // Subtle horizontal gridlines
        var gridBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 148, 163, 184));
        for (var i = 1; i <= 3; i++)
        {
            var y = h * i / 4.0;
            ChartCanvas.Children.Add(new Line { X1 = 0, Y1 = y, X2 = w, Y2 = y, Stroke = gridBrush, StrokeThickness = 1 });
        }

        if (_points.Count < 2) return;

        var step = w / Math.Max(1, _points.Count - 1);
        var linePoints = new PointCollection();
        var areaPoints = new PointCollection { new(0, h) };

        for (var i = 0; i < _points.Count; i++)
        {
            var x = i * step;
            var y = h - 4 - ((_points[i] / 100.0) * (h - 8));
            linePoints.Add(new(x, y));
            areaPoints.Add(new(x, y));
        }
        areaPoints.Add(new(w, h));

        ChartCanvas.Children.Add(new Polygon
        {
            Points = areaPoints,
            Fill = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(FillHex))
        });
        ChartCanvas.Children.Add(new Polyline
        {
            Points = linePoints,
            Stroke = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(StrokeHex)),
            StrokeThickness = 2
        });
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Wsoc.App.Controls;

public partial class RadialGauge : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(RadialGauge),
            new PropertyMetadata(0, (d, _) => ((RadialGauge)d).Redraw()));

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(RadialGauge),
            new PropertyMetadata("SCORE", (d, _) => ((RadialGauge)d).Redraw()));

    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(nameof(AccentColor), typeof(string), typeof(RadialGauge),
            new PropertyMetadata("", (d, _) => ((RadialGauge)d).Redraw()));

    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string AccentColor
    {
        get => (string)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public RadialGauge()
    {
        InitializeComponent();
        Loaded += (_, _) => Redraw();
    }

    private void Redraw()
    {
        var clamped = Math.Clamp(Value, 0, 100);
        LabelText.Text = Label;
        ValueText.Text = clamped.ToString();

        var colorHex = !string.IsNullOrWhiteSpace(AccentColor)
            ? AccentColor
            : clamped switch
            {
                >= 85 => "#10B981",
                >= 68 => "#38BDF8",
                >= 50 => "#F59E0B",
                _ => "#EF4444"
            };

        var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(colorHex));
        ArcPath.Stroke = brush;

        if (clamped <= 0)
        {
            ArcPath.Data = Geometry.Empty;
            return;
        }

        const double cx = 58.0;
        const double cy = 58.0;
        const double radius = 47.0;
        var angle = clamped >= 100 ? 359.9 : (clamped / 100.0) * 360.0;
        var startRad = -90.0 * Math.PI / 180.0;
        var endRad = (-90.0 + angle) * Math.PI / 180.0;

        var startPt = new System.Windows.Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
        var endPt = new System.Windows.Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

        var seg = new ArcSegment
        {
            Point = endPt,
            Size = new System.Windows.Size(radius, radius),
            IsLargeArc = angle > 180.0,
            SweepDirection = SweepDirection.Clockwise
        };
        var fig = new PathFigure { StartPoint = startPt, IsClosed = false };
        fig.Segments.Add(seg);
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        ArcPath.Data = geo;
    }
}

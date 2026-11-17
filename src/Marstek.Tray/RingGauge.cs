using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Marstek.Tray;

/// <summary>
/// A ring of segments that fill up clockwise from the top with the charge level, like the display
/// of a portable power station. While charging, the next segment blinks.
/// </summary>
internal sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(Brushes.LimeGreen, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsChargingProperty = DependencyProperty.Register(
        nameof(IsCharging), typeof(bool), typeof(RingGauge),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((RingGauge)d).UpdateBlinking()));

    private readonly DispatcherTimer _blinkTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private bool _blinkOn = true;

    public RingGauge()
    {
        _blinkTimer.Tick += (_, _) =>
        {
            _blinkOn = !_blinkOn;
            InvalidateVisual();
        };
        Loaded += (_, _) => UpdateBlinking();
        Unloaded += (_, _) => UpdateBlinking();
        IsVisibleChanged += (_, _) => UpdateBlinking(); // no timer while the window is hidden in the tray
    }

    /// <summary>Charge level, %.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush Track
    {
        get => (Brush)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public bool IsCharging
    {
        get => (bool)GetValue(IsChargingProperty);
        set => SetValue(IsChargingProperty, value);
    }

    public int Segments { get; set; } = 40;
    public double Thickness { get; set; } = 10;
    public double GapDegrees { get; set; } = 3;

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2) return;

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = size / 2 - Thickness / 2;
        var step = 360.0 / Segments;
        var lit = (int)Math.Round(Math.Clamp(Value, 0, 100) / 100 * Segments);

        var fillPen = new Pen(Fill, Thickness);
        var trackPen = new Pen(Track, Thickness);
        fillPen.Freeze();
        trackPen.Freeze();

        for (var i = 0; i < Segments; i++)
        {
            var start = -90 + i * step + GapDegrees / 2;
            var segment = Arc(center, radius, start, start + step - GapDegrees);

            if (i < lit)
            {
                dc.DrawGeometry(null, fillPen, segment);
            }
            else if (i == lit && IsCharging && _blinkOn)
            {
                dc.PushOpacity(0.55);
                dc.DrawGeometry(null, fillPen, segment);
                dc.Pop();
            }
            else
            {
                dc.DrawGeometry(null, trackPen, segment);
            }
        }
    }

    private void UpdateBlinking()
    {
        if (IsCharging && IsLoaded && IsVisible)
        {
            _blinkTimer.Start();
        }
        else
        {
            _blinkTimer.Stop();
            _blinkOn = true;
        }
    }

    private static Geometry Arc(Point center, double radius, double fromDegrees, double toDegrees)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(PointAt(center, radius, fromDegrees), isFilled: false, isClosed: false);
            context.ArcTo(PointAt(center, radius, toDegrees), new Size(radius, radius), 0,
                isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point PointAt(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Cos(radians), center.Y + radius * Math.Sin(radians));
    }
}

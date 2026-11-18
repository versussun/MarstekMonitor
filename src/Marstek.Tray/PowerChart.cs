using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Marstek.Core.Monitoring;
using Marstek.Tray.Localization;

namespace Marstek.Tray;

/// <summary>
/// A filled line chart of power over the last hour: the time axis runs from an hour ago (left) to now
/// (right), gaps in the readings (no connection) break the line, and hovering shows the reading under the mouse.
/// </summary>
internal sealed class PowerChart : FrameworkElement
{
    private const double AxisLabelHeight = 14;

    private IReadOnlyList<PowerSample> _samples = [];
    private TimeSpan _window = TimeSpan.FromHours(1);
    private DateTime _now = DateTime.Now;
    private Point? _mouse;

    public PowerChart()
    {
        MouseMove += (_, e) =>
        {
            _mouse = e.GetPosition(this);
            InvalidateVisual();
        };
        MouseLeave += (_, _) =>
        {
            _mouse = null;
            InvalidateVisual();
        };
        Cursor = Cursors.Cross;
    }

    public Brush Line { get; set; } = Brushes.White;
    public Brush Grid { get; set; } = Brushes.DimGray;
    public Brush Text { get; set; } = Brushes.Gray;

    public void Show(IReadOnlyList<PowerSample> samples, TimeSpan window, DateTime now)
    {
        _samples = samples.ToArray(); // a snapshot: the history keeps changing
        _window = window;
        _now = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var plotHeight = ActualHeight - AxisLabelHeight;
        if (width <= 0 || plotHeight <= 10) return;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, ActualHeight)); // catch the mouse everywhere

        var start = _now - _window;
        var max = NiceCeiling(Math.Max(100, _samples.Count > 0 ? _samples.Max(s => s.Watts) : 0));
        double X(DateTime t) => (t - start).TotalSeconds / _window.TotalSeconds * width;
        double Y(double watts) => plotHeight - Math.Clamp(watts / max, 0, 1) * (plotHeight - 2);

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var strings = Localizer.Text;

        // Grid: the top value and half of it, dashed; the time axis below.
        var gridPen = new Pen(Grid, 1) { DashStyle = new DashStyle([2, 3], 0) };
        gridPen.Freeze();
        foreach (var fraction in new[] { 1.0, 0.5 })
        {
            var y = Math.Round(Y(max * fraction)) + 0.5;
            dc.DrawLine(gridPen, new Point(0, y), new Point(width, y));
            var label = Label($"{max * fraction:0} {strings.Watt}", 10, Text, dpi);
            dc.DrawText(label, new Point(width - label.Width, y + 1));
        }
        var axisPen = new Pen(Grid, 1);
        axisPen.Freeze();
        dc.DrawLine(axisPen, new Point(0, plotHeight + 0.5), new Point(width, plotHeight + 0.5));

        DrawAxisLabels(dc, width, plotHeight, strings, dpi);

        if (_samples.Count == 0)
        {
            var empty = Label(strings.CollectingData, 12, Text, dpi);
            dc.DrawText(empty, new Point((width - empty.Width) / 2, (plotHeight - empty.Height) / 2));
            return;
        }

        // The line, broken where readings are missing for longer than a few poll intervals.
        var fill = Line.Clone();
        fill.Opacity = 0.18;
        fill.Freeze();
        var linePen = new Pen(Line, 1.6) { LineJoin = PenLineJoin.Round };
        linePen.Freeze();

        foreach (var run in Runs(_samples))
        {
            var points = run.Select(s => new Point(X(s.Time), Y(s.Watts))).ToList();
            if (points.Count == 1)
            {
                dc.DrawEllipse(Line, null, points[0], 1.6, 1.6);
                continue;
            }

            var area = new StreamGeometry();
            using (var context = area.Open())
            {
                context.BeginFigure(new Point(points[0].X, plotHeight), isFilled: true, isClosed: true);
                context.PolyLineTo(points, isStroked: false, isSmoothJoin: false);
                context.LineTo(new Point(points[^1].X, plotHeight), isStroked: false, isSmoothJoin: false);
            }
            area.Freeze();
            dc.DrawGeometry(fill, null, area);

            var line = new StreamGeometry();
            using (var context = line.Open())
            {
                context.BeginFigure(points[0], isFilled: false, isClosed: false);
                context.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
            }
            line.Freeze();
            dc.DrawGeometry(null, linePen, line);
        }

        DrawHover(dc, X, Y, plotHeight, width, strings, dpi);
    }

    private void DrawAxisLabels(DrawingContext dc, double width, double plotHeight, Strings strings, double dpi)
    {
        var minutes = (int)Math.Round(_window.TotalMinutes);
        var left = Label(strings.MinutesAgo(minutes), 10, Text, dpi);
        var middle = Label(strings.MinutesAgo(minutes / 2), 10, Text, dpi);
        var right = Label(strings.Now, 10, Text, dpi);
        var y = plotHeight + 2;
        dc.DrawText(left, new Point(0, y));
        dc.DrawText(middle, new Point((width - middle.Width) / 2, y));
        dc.DrawText(right, new Point(width - right.Width, y));
    }

    private void DrawHover(DrawingContext dc, Func<DateTime, double> x, Func<double, double> y,
        double plotHeight, double width, Strings strings, double dpi)
    {
        if (_mouse is not { } mouse || mouse.Y > plotHeight) return;

        var nearest = _samples.MinBy(s => Math.Abs(x(s.Time) - mouse.X))!;
        var point = new Point(x(nearest.Time), y(nearest.Watts));
        if (Math.Abs(point.X - mouse.X) > 24) return; // nothing measured near the mouse (a gap)

        var guide = new Pen(Text, 1);
        guide.Freeze();
        dc.DrawLine(guide, new Point(Math.Round(point.X) + 0.5, 0), new Point(Math.Round(point.X) + 0.5, plotHeight));
        dc.DrawEllipse(Line, null, point, 3, 3);

        var label = Label($"{nearest.Time:HH:mm} · {nearest.Watts:0} {strings.Watt}", 11, Line, dpi);
        var labelX = Math.Clamp(point.X - label.Width / 2, 0, width - label.Width);
        var box = new Rect(labelX - 4, 0, label.Width + 8, label.Height + 2);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(230, 14, 16, 19)), null, box, 3, 3);
        dc.DrawText(label, new Point(labelX, 1));
    }

    /// <summary>Splits the readings where the gap is longer than three typical poll intervals.</summary>
    private static IEnumerable<List<PowerSample>> Runs(IReadOnlyList<PowerSample> samples)
    {
        var gaps = samples.Zip(samples.Skip(1), (a, b) => (b.Time - a.Time).TotalSeconds).OrderBy(g => g).ToList();
        var typical = gaps.Count > 0 ? gaps[gaps.Count / 2] : 60;
        var limit = TimeSpan.FromSeconds(Math.Max(3 * typical, 180));

        var run = new List<PowerSample> { samples[0] };
        for (var i = 1; i < samples.Count; i++)
        {
            if (samples[i].Time - samples[i - 1].Time > limit)
            {
                yield return run;
                run = [];
            }
            run.Add(samples[i]);
        }
        yield return run;
    }

    /// <summary>100, 200, 500, 1000, 2000, 2500, 5000... — a round top for the scale.</summary>
    private static double NiceCeiling(double value)
    {
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
        foreach (var step in new[] { 1, 2, 2.5, 5, 10 })
        {
            if (step * magnitude >= value)
                return step * magnitude;
        }
        return 10 * magnitude;
    }

    private static FormattedText Label(string text, double size, Brush brush, double pixelsPerDip) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            size, brush, pixelsPerDip);
}

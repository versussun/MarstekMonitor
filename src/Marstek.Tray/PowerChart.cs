using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Marstek.Core.Monitoring;
using Marstek.Tray.Localization;

namespace Marstek.Tray;

/// <summary>
/// The last hour on one chart: output power as a filled line (watt scale on the right) and how long the
/// battery took to reply as a thin line on top (seconds scale on the left). The time axis runs from an hour
/// ago (left) to now (right), gaps in the readings (no connection) break the lines, and hovering shows
/// both readings under the mouse.
/// </summary>
internal sealed class PowerChart : FrameworkElement
{
    private const double AxisLabelHeight = 14;
    private const double HoverReach = 24; // px: farther than this from a reading — nothing to show (a gap)

    private IReadOnlyList<PowerSample> _samples = [];
    private IReadOnlyList<PowerSample> _replyTimes = [];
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

    /// <summary>Output power line and fill.</summary>
    public Brush Line { get; set; } = Brushes.White;

    /// <summary>Reply time line and its scale.</summary>
    public Brush ReplyLine { get; set; } = Brushes.Yellow;

    public Brush Grid { get; set; } = Brushes.DimGray;
    public Brush Text { get; set; } = Brushes.Gray;

    /// <param name="samples">Output power, W.</param>
    /// <param name="replyTimes">How long the slowest request of each poll took, s.</param>
    public void Show(IReadOnlyList<PowerSample> samples, IReadOnlyList<PowerSample> replyTimes, TimeSpan window, DateTime now)
    {
        _samples = samples.ToArray(); // snapshots: the histories keep changing
        _replyTimes = replyTimes.ToArray();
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
        var maxWatts = NiceCeiling(Math.Max(100, _samples.Count > 0 ? _samples.Max(s => s.Watts) : 0));
        var maxSeconds = NiceCeiling(Math.Max(0.5, _replyTimes.Count > 0 ? _replyTimes.Max(s => s.Watts) : 0));
        var scales = new Scales(
            t => (t - start).TotalSeconds / _window.TotalSeconds * width,
            watts => plotHeight - Math.Clamp(watts / maxWatts, 0, 1) * (plotHeight - 2),
            seconds => plotHeight - Math.Clamp(seconds / maxSeconds, 0, 1) * (plotHeight - 2));

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var strings = Localizer.Text;

        // Grid: the top value and half of it, dashed — watts on the right, seconds on the left; the time axis below.
        var gridPen = new Pen(Grid, 1) { DashStyle = new DashStyle([2, 3], 0) };
        gridPen.Freeze();
        foreach (var fraction in new[] { 1.0, 0.5 })
        {
            var y = Math.Round(scales.Watts(maxWatts * fraction)) + 0.5;
            dc.DrawLine(gridPen, new Point(0, y), new Point(width, y));
            var watts = Label($"{maxWatts * fraction:0} {strings.Watt}", 10, Text, dpi);
            dc.DrawText(watts, new Point(width - watts.Width, y + 1));
            if (_replyTimes.Count > 0)
                dc.DrawText(Label(ScaleSeconds(maxSeconds * fraction, strings), 10, ReplyLine, dpi), new Point(0, y + 1));
        }
        var axisPen = new Pen(Grid, 1);
        axisPen.Freeze();
        dc.DrawLine(axisPen, new Point(0, plotHeight + 0.5), new Point(width, plotHeight + 0.5));

        DrawAxisLabels(dc, width, plotHeight, strings, dpi);

        if (_samples.Count == 0 && _replyTimes.Count == 0)
        {
            var empty = Label(strings.CollectingData, 12, Text, dpi);
            dc.DrawText(empty, new Point((width - empty.Width) / 2, (plotHeight - empty.Height) / 2));
            return;
        }

        DrawOutput(dc, scales, plotHeight);
        DrawReplyTimes(dc, scales);
        DrawHover(dc, scales, plotHeight, width, strings, dpi);
    }

    private sealed record Scales(Func<DateTime, double> X, Func<double, double> Watts, Func<double, double> Seconds);

    /// <summary>Output: a filled line, broken where readings are missing for longer than a few poll intervals.</summary>
    private void DrawOutput(DrawingContext dc, Scales scales, double plotHeight)
    {
        if (_samples.Count == 0) return;

        var fill = Line.Clone();
        fill.Opacity = 0.18;
        fill.Freeze();
        var linePen = new Pen(Line, 1.6) { LineJoin = PenLineJoin.Round };
        linePen.Freeze();

        foreach (var run in Runs(_samples))
        {
            var points = run.Select(s => new Point(scales.X(s.Time), scales.Watts(s.Watts))).ToList();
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
            DrawPolyline(dc, linePen, points);
        }
    }

    /// <summary>Reply time: a thin line without fill, over the output.</summary>
    private void DrawReplyTimes(DrawingContext dc, Scales scales)
    {
        if (_replyTimes.Count == 0) return;

        var pen = new Pen(ReplyLine, 1.3) { LineJoin = PenLineJoin.Round };
        pen.Freeze();

        foreach (var run in Runs(_replyTimes))
        {
            var points = run.Select(s => new Point(scales.X(s.Time), scales.Seconds(s.Watts))).ToList();
            if (points.Count == 1)
                dc.DrawEllipse(ReplyLine, null, points[0], 1.4, 1.4);
            else
                DrawPolyline(dc, pen, points);
        }
    }

    private static void DrawPolyline(DrawingContext dc, Pen pen, List<Point> points)
    {
        var line = new StreamGeometry();
        using (var context = line.Open())
        {
            context.BeginFigure(points[0], isFilled: false, isClosed: false);
            context.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
        }
        line.Freeze();
        dc.DrawGeometry(null, pen, line);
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

    /// <summary>"17:42 · 173 W · 0.31 s" for the poll nearest to the mouse, each value in its line color.</summary>
    private void DrawHover(DrawingContext dc, Scales scales, double plotHeight, double width, Strings strings, double dpi)
    {
        if (_mouse is not { } mouse || mouse.Y > plotHeight) return;

        var power = Nearest(_samples, scales, mouse.X);
        var reply = Nearest(_replyTimes, scales, mouse.X);
        if (power is null && reply is null) return;

        // Both series are recorded at the same poll; one of them may be missing (no connection → no output).
        var anchor = power is not null && (reply is null || Math.Abs(scales.X(power.Time) - mouse.X) <= Math.Abs(scales.X(reply.Time) - mouse.X))
            ? power
            : reply!;
        var x = scales.X(anchor.Time);
        if (power is not null && Math.Abs(scales.X(power.Time) - x) > HoverReach / 2) power = null;
        if (reply is not null && Math.Abs(scales.X(reply.Time) - x) > HoverReach / 2) reply = null;

        var guide = new Pen(Text, 1);
        guide.Freeze();
        dc.DrawLine(guide, new Point(Math.Round(x) + 0.5, 0), new Point(Math.Round(x) + 0.5, plotHeight));
        if (power is not null) dc.DrawEllipse(Line, null, new Point(scales.X(power.Time), scales.Watts(power.Watts)), 3, 3);
        if (reply is not null) dc.DrawEllipse(ReplyLine, null, new Point(scales.X(reply.Time), scales.Seconds(reply.Watts)), 2.6, 2.6);

        var text = $"{anchor.Time:HH:mm}";
        var wattsText = power is not null ? $"{power.Watts:0} {strings.Watt}" : null;
        var secondsText = reply is not null ? StateText.Seconds(reply.Watts) : null;
        if (wattsText is not null) text += " · " + wattsText;
        if (secondsText is not null) text += " · " + secondsText;

        var label = Label(text, 11, Text, dpi);
        if (wattsText is not null) label.SetForegroundBrush(Line, text.IndexOf(wattsText, StringComparison.Ordinal), wattsText.Length);
        if (secondsText is not null) label.SetForegroundBrush(ReplyLine, text.LastIndexOf(secondsText, StringComparison.Ordinal), secondsText.Length);

        var labelX = Math.Clamp(x - label.Width / 2, 0, width - label.Width);
        var box = new Rect(labelX - 4, 0, label.Width + 8, label.Height + 2);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(230, 14, 16, 19)), null, box, 3, 3);
        dc.DrawText(label, new Point(labelX, 1));
    }

    private static PowerSample? Nearest(IReadOnlyList<PowerSample> samples, Scales scales, double mouseX)
    {
        if (samples.Count == 0) return null;
        var nearest = samples.MinBy(s => Math.Abs(scales.X(s.Time) - mouseX))!;
        return Math.Abs(scales.X(nearest.Time) - mouseX) <= HoverReach ? nearest : null;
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

    /// <summary>A scale value in seconds: "0.25 s", "0.5 s", "12.5 s", "25 s".</summary>
    private static string ScaleSeconds(double seconds, Strings strings) =>
        $"{seconds.ToString("0.##", CultureInfo.InvariantCulture)} {strings.Seconds}";

    /// <summary>…0.25, 0.5, 1, 2, 2.5, 5, 10… 100, 200, 500, 1000, 2000, 2500, 5000… — a round top for the scale.</summary>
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

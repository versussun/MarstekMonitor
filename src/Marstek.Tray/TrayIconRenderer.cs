using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Marstek.Core.Monitoring;

namespace Marstek.Tray;

/// <summary>
/// Draws the tray icon: a battery outline with the percentage inside, colored by charge level.
/// Below the warning threshold the whole battery turns red with a white number.
/// </summary>
internal static class TrayIconRenderer
{
    private enum Level { Unknown, Good, Medium, Low, FullOnGrid }

    private sealed record Palette(Color Good, Color Medium, Color Low, Color Unknown, Color FullOnGrid);

    // Windows does not recolor icons for the taskbar theme, hence two palettes.
    // Blue: fully charged and running on grid power — nothing to worry about.
    private static readonly Palette OnDarkTaskbar = new(Rgb(0x4ADE80), Rgb(0xFBBF24), Rgb(0xF87171), Rgb(0xA1A1AA), Rgb(0x60A5FA));
    private static readonly Palette OnLightTaskbar = new(Rgb(0x15803D), Rgb(0xB45309), Rgb(0xB91C1C), Rgb(0x52525B), Rgb(0x1D4ED8));
    private static readonly Color AlertFill = Rgb(0xDC2626);

    private static readonly Lazy<FontFamily> RegularFamily = new(() => FindFamily("Segoe UI"));
    private static readonly Lazy<FontFamily> CondensedFamily = new(() =>
        FindFamily("Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Bahnschrift SemiBold SemiConden", "Segoe UI"));

    /// <summary>Tray icon size for the current display scale (16 px at 100 %).</summary>
    public static int TraySize => Math.Max(16, System.Windows.Forms.SystemInformation.SmallIconSize.Width);

    /// <summary>Appearance key: if it hasn't changed, the icon doesn't need redrawing.</summary>
    public static string Key(MonitorState state, int lowPercent, int size, bool lightTaskbar) =>
        $"{Label(state)}|{GetLevel(state, lowPercent)}|{size}|{lightTaskbar}";

    public static Icon RenderIcon(MonitorState state, int lowPercent, int size, bool lightTaskbar)
    {
        using var bitmap = RenderBitmap(state, lowPercent, size, lightTaskbar);
        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone(); // the clone owns its own copy of the handle
        }
        finally
        {
            DestroyIcon(handle); // otherwise GDI handles leak on every update
        }
    }

    public static Bitmap RenderBitmap(MonitorState state, int lowPercent, int size, bool lightTaskbar)
    {
        var palette = lightTaskbar ? OnLightTaskbar : OnDarkTaskbar;
        var level = GetLevel(state, lowPercent);
        var color = level switch
        {
            Level.Good => palette.Good,
            Level.Medium => palette.Medium,
            Level.Low => palette.Low,
            Level.FullOnGrid => palette.FullOnGrid,
            _ => palette.Unknown,
        };
        var alert = level == Level.Low;

        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half; // shape edges land exactly on pixels
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var geometry = BatteryGeometry.For(size);

        using (var nubBrush = new SolidBrush(alert ? AlertFill : color))
        using (var nubPath = RoundedRect(geometry.Nub, geometry.Nub.Width / 2))
        {
            g.FillPath(nubBrush, nubPath);
        }

        var label = Label(state);

        if (alert)
        {
            // Low charge: a solid red battery with a white number — visible from afar.
            using var bodyPath = RoundedRect(geometry.Body, geometry.Radius);
            using var fill = new SolidBrush(AlertFill);
            g.FillPath(fill, bodyPath);
            DrawFittedText(g, label, geometry.TextArea, Color.White);
            return bitmap;
        }

        using (var outlinePath = RoundedRect(geometry.Outline, geometry.Radius - geometry.Stroke / 2))
        using (var pen = new Pen(color, geometry.Stroke))
        {
            g.DrawPath(pen, outlinePath);
        }

        if (label == "100" && size < 20)
        {
            // "100" is unreadable at 16 px — a full battery is clearer.
            using var interiorPath = RoundedRect(RectangleF.Inflate(geometry.Interior, -1, -1), 0);
            using var fill = new SolidBrush(color);
            g.FillPath(fill, interiorPath);
            return bitmap;
        }

        DrawFittedText(g, label, geometry.TextArea, color);
        return bitmap;
    }

    private static string Label(MonitorState state) =>
        state.Soc is { } soc ? Math.Round(soc).ToString("0") : state.Connection == ConnectionStatus.Connecting ? "…" : "?";

    private static Level GetLevel(MonitorState state, int lowPercent)
    {
        if (state.Soc is not { } soc || state.Connection == ConnectionStatus.Offline)
            return Level.Unknown;

        if (Math.Round(soc) >= 100 && state.GridPresent == true)
            return Level.FullOnGrid;

        var low = lowPercent > 0 ? lowPercent : 20;
        if (soc <= low) return Level.Low;
        return soc < 50 ? Level.Medium : Level.Good;
    }

    /// <summary>Picks the largest font at which the digits fit inside the body, and centers them.</summary>
    private static void DrawFittedText(Graphics g, string text, RectangleF area, Color color)
    {
        var family = text.Length >= 3 ? CondensedFamily.Value : RegularFamily.Value;
        var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
        using var format = StringFormat.GenericTypographic; // each call returns a new object

        for (var emSize = area.Height * 1.6f; emSize >= 4; emSize -= 0.25f)
        {
            // Bounds of the digits' actual ink, without the font's line spacing.
            using var path = new GraphicsPath();
            path.AddString(text, family, (int)style, emSize, PointF.Empty, format);
            var ink = path.GetBounds();
            if (ink.Width > area.Width || ink.Height > area.Height)
                continue;

            var originX = MathF.Round(area.X + area.Width / 2 - (ink.X + ink.Width / 2));
            var originY = MathF.Round(area.Y + area.Height / 2 - (ink.Y + ink.Height / 2));

            using var font = new Font(family, emSize, style, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, new PointF(originX, originY), format);
            return;
        }
    }

    /// <summary>Battery geometry aligned to the pixel grid for crisp lines.</summary>
    private readonly record struct BatteryGeometry(
        RectangleF Body, RectangleF Outline, RectangleF Interior, RectangleF TextArea,
        RectangleF Nub, float Stroke, float Radius)
    {
        public static BatteryGeometry For(int size)
        {
            var stroke = Math.Max(1f, MathF.Round(size / 13f));
            var nubWidth = Math.Max(1f, MathF.Round(size * 0.08f));

            // Heights share the parity of the size, so the body centers exactly on pixels.
            var bodyHeight = MathF.Round(size * 0.72f);
            if ((size - (int)bodyHeight) % 2 != 0) bodyHeight -= 1;
            var nubHeight = MathF.Round(size * 0.375f);
            if ((size - (int)nubHeight) % 2 != 0) nubHeight -= 1;

            var body = new RectangleF(0, (size - bodyHeight) / 2, size - nubWidth, bodyHeight);
            var outline = RectangleF.Inflate(body, -stroke / 2, -stroke / 2);
            var interior = RectangleF.Inflate(body, -stroke, -stroke);
            // At 16 px every pixel counts: the digits almost touch the outline.
            var textArea = size >= 20
                ? RectangleF.Inflate(interior, -1f, -1f)
                : RectangleF.Inflate(interior, 0f, -0.5f);
            var nub = new RectangleF(body.Right - stroke / 2, (size - nubHeight) / 2, nubWidth + stroke / 2, nubHeight);
            var radius = Math.Max(1.5f, size * 0.14f);

            return new BatteryGeometry(body, outline, interior, textArea, nub, stroke, radius);
        }
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        radius = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        if (radius <= 0.01f)
        {
            path.AddRectangle(r);
            return path;
        }

        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static FontFamily FindFamily(params string[] names)
    {
        using var installed = new InstalledFontCollection();
        foreach (var name in names)
        {
            var match = installed.Families.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return new FontFamily(match.Name);
        }
        return FontFamily.GenericSansSerif;
    }

    private static Color Rgb(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}

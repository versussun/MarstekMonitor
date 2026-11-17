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

    // Battery fill: light enough for black digits. Blue — fully charged and running on grid power.
    private static readonly Palette Fill = new(Rgb(0x4ADE80), Rgb(0xFBBF24), Rgb(0xF87171), Rgb(0xA1A1AA), Rgb(0x60A5FA));

    // Windows does not recolor icons for the taskbar theme: on a light taskbar the battery gets a darker edge.
    private static readonly Palette EdgeOnLightTaskbar = new(Rgb(0x15803D), Rgb(0xB45309), Rgb(0xB91C1C), Rgb(0x52525B), Rgb(0x1D4ED8));

    // Lightning bolt inside a charging battery, under the digits.
    private static readonly Color BoltColor = Rgb(0xFEF08A);
    private static readonly Color BoltEdgeColor = Rgb(0xC2410C);

    private static readonly Lazy<FontFamily> RegularFamily = new(() => FindFamily("Segoe UI"));
    private static readonly Lazy<FontFamily> CondensedFamily = new(() =>
        FindFamily("Bahnschrift SemiBold Condensed", "Bahnschrift Condensed", "Bahnschrift SemiBold SemiConden", "Segoe UI"));

    /// <summary>Tray icon size for the current display scale (16 px at 100 %).</summary>
    public static int TraySize => Math.Max(16, System.Windows.Forms.SystemInformation.SmallIconSize.Width);

    /// <summary>Appearance key: if it hasn't changed, the icon doesn't need redrawing.</summary>
    public static string Key(MonitorState state, int lowPercent, int size, bool lightTaskbar) =>
        $"{Label(state)}|{GetLevel(state, lowPercent)}|{OnGridPower(state)}|{size}|{lightTaskbar}";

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
        var level = GetLevel(state, lowPercent);
        Color Pick(Palette palette) => level switch
        {
            Level.Good => palette.Good,
            Level.Medium => palette.Medium,
            Level.Low => palette.Low,
            Level.FullOnGrid => palette.FullOnGrid,
            _ => palette.Unknown,
        };

        // A solid battery in the level color with black digits. The fill uses the light shades so black
        // stays readable; on a light taskbar a darker edge keeps the light battery from blending in.
        var fill = Pick(Fill);
        var edge = lightTaskbar ? Pick(EdgeOnLightTaskbar) : fill;

        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half; // shape edges land exactly on pixels
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var onGrid = OnGridPower(state);
        var geometry = BatteryGeometry.For(size);

        using (var nubBrush = new SolidBrush(edge))
        using (var nubPath = RoundedRect(geometry.Nub, geometry.Nub.Width / 2))
        {
            g.FillPath(nubBrush, nubPath);
        }

        using (var bodyPath = RoundedRect(geometry.Body, geometry.Radius))
        using (var bodyBrush = new SolidBrush(fill))
        {
            g.FillPath(bodyBrush, bodyPath);
        }

        if (lightTaskbar)
        {
            var width = Math.Max(1, geometry.Stroke / 2);
            using var outlinePath = RoundedRect(RectangleF.Inflate(geometry.Body, -width / 2, -width / 2), geometry.Radius - width / 2);
            using var pen = new Pen(edge, width);
            g.DrawPath(pen, outlinePath);
        }

        // On grid power (charging, or full with the grid powering the socket): a light yellow lightning
        // bolt in front of the battery, the full height of the icon (it sticks out past the battery's
        // edges), with the digits on top of it. No bolt during an outage.
        if (onGrid)
        {
            var boltWidth = size * 0.62f;
            var center = geometry.Body.X + geometry.Body.Width / 2;
            DrawBolt(g, new RectangleF(center - boltWidth / 2, 0, boltWidth, size), size);
        }

        var label = Label(state);

        // "100" is unreadable at 16 px — a full solid battery says it better.
        if (!(label == "100" && size < 20))
            DrawFittedText(g, label, geometry.TextArea, Color.Black);

        return bitmap;
    }

    private static bool OnGridPower(MonitorState state) =>
        state.Connection == ConnectionStatus.Online &&
        (state.GridPresent == true || state.Trend == ChargeTrend.Charging);

    /// <summary>A lightning bolt filling the given rectangle.</summary>
    private static void DrawBolt(Graphics g, RectangleF area, int size)
    {
        PointF At(float fx, float fy) => new(area.X + fx * area.Width, area.Y + fy * area.Height);

        using var path = new GraphicsPath();
        path.AddPolygon(new[]
        {
            At(0.68f, 0f), At(0.08f, 0.58f), At(0.44f, 0.58f),
            At(0.32f, 1f), At(0.92f, 0.42f), At(0.56f, 0.42f),
        });

        // A dark orange edge separates the light bolt from the battery fill and from a light taskbar.
        using var edge = new Pen(BoltEdgeColor, Math.Max(1f, size / 16f)) { LineJoin = LineJoin.Round };
        g.DrawPath(edge, path);
        using var brush = new SolidBrush(BoltColor);
        g.FillPath(brush, path);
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
            if (((int)bodyHeight - (int)nubHeight) % 2 != 0) nubHeight -= 1;

            var bodyTop = (size - bodyHeight) / 2;
            var body = new RectangleF(0, bodyTop, size - nubWidth, bodyHeight);
            var outline = RectangleF.Inflate(body, -stroke / 2, -stroke / 2);
            var interior = RectangleF.Inflate(body, -stroke, -stroke);
            // At 16 px every pixel counts: the digits almost touch the outline.
            var textArea = size >= 20
                ? RectangleF.Inflate(interior, -1f, -1f)
                : RectangleF.Inflate(interior, 0f, -0.5f);
            var nub = new RectangleF(body.Right - stroke / 2, bodyTop + (bodyHeight - nubHeight) / 2, nubWidth + stroke / 2, nubHeight);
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

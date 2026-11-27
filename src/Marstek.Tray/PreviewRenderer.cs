using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Marstek.Core;
using Marstek.Core.Monitoring;
using Marstek.Tray.Localization;
using Drawing = System.Drawing;

namespace Marstek.Tray;

/// <summary>
/// For development: MarstekMonitor.exe --preview &lt;folder&gt; saves tray icons
/// for various states plus window snapshots, to check the look without a battery.
/// </summary>
internal static class PreviewRenderer
{
    private static readonly DateTime SampleTime = DateTime.Today.AddHours(17).AddMinutes(30);

    private static readonly (string Name, MonitorState State)[] Samples =
    [
        ("connecting", MonitorState.Connecting),
        ("100", Estimated(Online(100, 5120, ChargeTrend.Idle) with { OffGridPowerW = 157, GridPowerW = 0, PvPowerW = 0 })),
        ("87", Estimated(Online(87, 4454, ChargeTrend.Discharging) with { OffGridPowerW = 173, GridPowerW = 0, PvPowerW = 0 }) with
        {
            LastCalls = [Call("ES.GetStatus", 0.31), Call("Bat.GetStatus", 0.35)],
        }),
        ("42", Estimated(Online(42, 2150, ChargeTrend.Charging) with { OffGridPowerW = 150, GridPowerW = -1483, PvPowerW = 0 }) with
        {
            LastCalls = [Call("ES.GetStatus", 11.2, attempts: 2)],
        }),
        ("18", Estimated(Online(18, 920, ChargeTrend.Discharging) with { OffGridPowerW = 1200, GridPowerW = 0, PvPowerW = 0 })),
        ("5", Estimated(Online(5, 256, ChargeTrend.Discharging) with { OffGridPowerW = 90, GridPowerW = 0, PvPowerW = 0 })),
        ("offline", Online(63, 3225, ChargeTrend.Unknown) with
        {
            Connection = ConnectionStatus.Offline,
            LastCalls = [Call("ES.GetStatus", null, attempts: 2), Call("Bat.GetStatus", null, attempts: 2)],
        }),
        ("none", MonitorState.NotConfigured),
        ("75 charging", Estimated(Online(75, 3840, ChargeTrend.Charging) with { OffGridPowerW = 150, GridPowerW = -1483, PvPowerW = 0 })),
        ("100 charging", Estimated(Online(99.6, 5100, ChargeTrend.Charging) with { OffGridPowerW = 0, GridPowerW = -200, PvPowerW = 0 })),
    ];

    public static void Render(string directory)
    {
        Directory.CreateDirectory(directory);
        RenderIconSheet(Path.Combine(directory, "tray-icons.png"));
        File.WriteAllText(Path.Combine(directory, "tray-size.txt"), TrayIconRenderer.TraySize.ToString());

        FillSampleHistory(App.Current.OutputHistory, App.Current.ReplyTimeHistory);

        // Window, tooltips and notifications in every language: window.png, window-uk.png, texts-uk.txt...
        foreach (var language in Localizer.All)
        {
            App.Current.Settings.Language = language.Code; // so the language list shows it as selected
            Localizer.Set(language.Code);
            var suffix = language.Code == "en" ? "" : "-" + language.Code;

            RenderWindow(Path.Combine(directory, $"window{suffix}.png"), Samples[2].State);
            RenderWindow(Path.Combine(directory, $"window-charging{suffix}.png"), Samples[3].State);
            RenderWindow(Path.Combine(directory, $"window-offline{suffix}.png"), Samples[6].State);
            RenderWindow(Path.Combine(directory, $"window-low{suffix}.png"), Samples[4].State);
            RenderWindow(Path.Combine(directory, $"window-grid{suffix}.png"), Samples[1].State);
            RenderWindow(Path.Combine(directory, $"window-settings{suffix}.png"), Samples[2].State, settingsOpen: true);
            WriteTexts(Path.Combine(directory, $"texts-{language.Code}.txt"));
        }

        // Live switch: the window opens in English and is switched to the last language while open.
        App.Current.Settings.Language = Localizer.All[0].Code;
        Localizer.Set(Localizer.All[0].Code);
        RenderWindow(Path.Combine(directory, "window-switched.png"), Samples[2].State, whileOpen: () =>
        {
            App.Current.Settings.Language = Localizer.All[^1].Code;
            Localizer.Set(Localizer.All[^1].Code);
        });
    }

    /// <summary>
    /// An hour of readings once a minute: ~160 W output, a kettle at ~1.8 kW for four minutes, and a few
    /// minutes without a connection (a gap in the output; unanswered requests show as reply-time spikes).
    /// Replies take ~0.3 s, one needed a retry (~10 s).
    /// </summary>
    private static void FillSampleHistory(PowerHistory output, PowerHistory replyTimes)
    {
        var now = DateTime.Now;
        for (var minute = 60; minute >= 0; minute--)
        {
            var time = now.AddMinutes(-minute);
            if (minute is >= 20 and <= 24)
            {
                if (minute is 23 or 21) replyTimes.Add(time, 20.1); // polls that got no reply (paused 2 min apart)
                continue;
            }

            var watts = minute is >= 38 and <= 41 ? 1780 + 40 * Math.Sin(minute) : 160 + 15 * Math.Sin(minute / 3.0);
            output.Add(time, watts);
            replyTimes.Add(time, minute == 47 ? 10.4 : 0.3 + 0.08 * Math.Sin(minute / 2.0));
        }
    }

    /// <summary>Tooltips for every sample state plus every notification, to proofread a translation.</summary>
    private static void WriteTexts(string path)
    {
        var lines = new List<string>();
        foreach (var (name, state) in Samples)
        {
            var tooltip = StateText.Tooltip(state);
            lines.Add($"[{name}] tooltip, {tooltip.Length} chars:");
            lines.Add(tooltip);
            lines.Add("");
        }

        Alert[] alerts =
        [
            new(AlertKind.LowCharge, 19, 20),
            new(AlertKind.CriticalCharge, 9, 10),
            new(AlertKind.ConnectionLost, LastSeen: SampleTime),
            new(AlertKind.ConnectionLost),
        ];
        foreach (var hours in new[] { 0.3, 0.99, 1.0, 4.64, 9.99, 22.2, 47.6, 75.0 })
            lines.Add($"[{hours} h] {StateText.Duration(TimeSpan.FromHours(hours))}");
        lines.Add("");

        foreach (var alert in alerts)
            lines.Add($"[{alert.Kind}] {StateText.AlertTitle(alert)} — {StateText.AlertMessage(alert)}");

        File.WriteAllLines(path, lines);
    }

    /// <summary>A request of the last poll; seconds null — no reply.</summary>
    private static CallReport Call(string method, double? seconds, int attempts = 1) =>
        new(method, attempts, seconds is null ? null : attempts,
            TimeSpan.FromSeconds(seconds ?? 20), TimeSpan.FromSeconds(seconds ?? 20));

    private static MonitorState Online(double soc, double remainingWh, ChargeTrend trend) =>
        new(ConnectionStatus.Online, soc, remainingWh, 5120, 24, trend, SampleTime, null);

    /// <summary>Adds the time estimate the way the monitor does, with the factory DOD of 88 %.</summary>
    private static MonitorState Estimated(MonitorState state)
    {
        var estimator = new RuntimeEstimator();

        // An outage is recognized by the remaining Wh going down between polls.
        if (state.Trend == ChargeTrend.Discharging)
            estimator.Update(state with { RemainingWh = state.RemainingWh + 5, LastUpdated = SampleTime.AddMinutes(-2) }, 88);

        return estimator.Update(state, 88) is { } reading
            ? state with
            {
                Trend = reading.Trend,
                Estimate = reading.Estimate,
                GridPresent = reading.GridPresent,
                BatteryPowerW = reading.BatteryPowerW,
            }
            : state;
    }

    /// <summary>Rows are 16/20/24/32 px sizes: actual size on the left, ×4 zoom on the right.</summary>
    private static void RenderIconSheet(string path)
    {
        int[] sizes = [16, 24, 32];
        const int zoom = 4;
        const int cell = 32 * zoom + 12;
        var panelHeight = 12 + sizes.Length * cell;
        var width = 12 + Samples.Length * 40 + 24 + Samples.Length * cell;

        // Dark taskbar on top, light taskbar below.
        (bool Light, Drawing.Color Background)[] panels =
        [
            (false, Drawing.Color.FromArgb(32, 32, 32)),
            (true, Drawing.Color.FromArgb(243, 243, 243)),
        ];

        using var sheet = new Drawing.Bitmap(width, panelHeight * panels.Length);
        using var g = Drawing.Graphics.FromImage(sheet);
        g.InterpolationMode = Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.Half;

        for (var p = 0; p < panels.Length; p++)
        {
            var top = p * panelHeight;
            using (var background = new Drawing.SolidBrush(panels[p].Background))
                g.FillRectangle(background, 0, top, width, panelHeight);

            for (var row = 0; row < sizes.Length; row++)
            {
                var size = sizes[row];
                var y = top + 12 + row * cell;
                for (var col = 0; col < Samples.Length; col++)
                {
                    using var icon = TrayIconRenderer.RenderBitmap(Samples[col].State, 20, size, panels[p].Light);
                    g.DrawImage(icon, 12 + col * 40, y);
                    g.DrawImage(icon, new Drawing.Rectangle(12 + Samples.Length * 40 + 24 + col * cell, y, size * zoom, size * zoom));
                }
            }
        }

        sheet.Save(path, Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>Keeps the UI thread processing (layout, animations, timers) for a while.</summary>
    private static void Wait(TimeSpan time)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = time };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    private static void RenderWindow(string path, MonitorState state, bool settingsOpen = false, Action? whileOpen = null)
    {
        var window = new MainWindow
        {
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
        };
        window.SettingsExpander.IsExpanded = settingsOpen; // before Show: collapsing later is animated
        window.Show();
        window.ShowState(state);
        whileOpen?.Invoke();
        Wait(TimeSpan.FromMilliseconds(600)); // let theme animations (the settings expander) finish
        window.UpdateLayout();

        var content = (FrameworkElement)window.Content;
        var width = content.ActualWidth + content.Margin.Left + content.Margin.Right;
        var height = content.ActualHeight + content.Margin.Top + content.Margin.Bottom;
        var dpi = VisualTreeHelper.GetDpi(window);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bounds = new Rect(0, 0, width, height);
            dc.DrawRectangle(OpaqueBackground(window), null, bounds);
            dc.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center }, null, bounds);
        }

        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(width * dpi.DpiScaleX), (int)Math.Ceiling(height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(path))
            encoder.Save(file);

        window.Close();
    }

    private static Brush OpaqueBackground(Window window)
    {
        foreach (var candidate in new[]
                 {
                     window.Background,
                     window.TryFindResource("ApplicationBackgroundBrush") as Brush,
                     window.TryFindResource("SolidBackgroundFillColorBaseBrush") as Brush,
                 })
        {
            if (candidate is SolidColorBrush { Color.A: 255 }) return candidate;
        }

        return Brushes.White;
    }
}

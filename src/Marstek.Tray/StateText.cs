using System.Globalization;
using Marstek.Core.Monitoring;
using Marstek.Tray.Localization;

namespace Marstek.Tray;

/// <summary>Texts for the tray tooltip, the window and notifications, in the current language.</summary>
internal static class StateText
{
    private static Strings T => Localizer.Text;

    public static string Soc(MonitorState state) =>
        state.Soc is { } soc ? $"{soc:0} %" : "—";

    /// <summary>The state in words; idle on grid power reads "on grid power".</summary>
    public static string Trend(MonitorState state) =>
        state.Trend == ChargeTrend.Idle && state.GridPresent == true ? T.OnGridPower : Trend(state.Trend);

    public static string Trend(ChargeTrend trend) => trend switch
    {
        ChargeTrend.Charging => T.Charging,
        ChargeTrend.Discharging => T.Discharging,
        ChargeTrend.Idle => T.Idle,
        _ => "",
    };

    public static string Energy(MonitorState state)
    {
        var parts = new List<string>();
        if (state.RemainingWh is { } remaining && state.RatedWh is { } rated)
            parts.Add(T.EnergyOf(Number(remaining), Number(rated), T.WattHour));
        if (state.TemperatureC is { } temperature)
            parts.Add($"{temperature:0} °C");
        return string.Join(" · ", parts);
    }

    /// <summary>Power for display: "173 W", or a dash if the firmware did not send it.</summary>
    public static string Power(double? watts) =>
        watts is { } w ? $"{Number(w)} {T.Watt}" : "—";

    /// <summary>Battery power with a sign: "+1483 W" charging, "−173 W" discharging; empty when idle or unknown.</summary>
    public static string BatteryPower(MonitorState state) =>
        state.BatteryPowerW is { } w && Math.Abs(w) >= 1
            ? $"{(w > 0 ? "+" : "−")}{Number(Math.Abs(w))} {T.Watt}"
            : "";

    /// <summary>Power line for the tray tooltip.</summary>
    public static string Powers(MonitorState state) =>
        state.HasPowerData ? T.TooltipPowers(Power(state.InputW), Power(state.ConsumptionW)) : "";

    /// <summary>"≈ 22 h left" / "Full in ≈ 4 h 40 min"; empty when idle, unknown or the data is not fresh.</summary>
    public static string Estimate(MonitorState state) => FormatEstimate(state, T.TimeLeft, T.TimeToFull);

    /// <summary>
    /// A rounded duration: the estimate depends on a load that keeps changing, so minutes are shown
    /// only for short times — "45 min", "4 h 40 min" (5-minute steps), "22 h", "3 d 4 h".
    /// </summary>
    public static string Duration(TimeSpan time)
    {
        if (time.TotalMinutes < 59.5)
            return T.Minutes(Math.Max(1, (int)Math.Round(time.TotalMinutes)));

        if (time.TotalHours < 10)
        {
            var minutes = (int)(Math.Round(time.TotalMinutes / 5) * 5);
            return minutes % 60 == 0 ? T.Hours(minutes / 60) : T.HoursMinutes(minutes / 60, minutes % 60);
        }

        var hours = (int)Math.Round(time.TotalHours);
        return hours < 48 ? T.Hours(hours) : T.DaysHours(hours / 24, hours % 24);
    }

    private static string FormatEstimate(MonitorState state, Func<string, string> timeLeft, Func<string, string> timeToFull)
    {
        if (state.Connection != ConnectionStatus.Online || state.Estimate is not { } estimate) return "";

        return estimate.Kind switch
        {
            EstimateKind.UntilEmpty when estimate.Time <= TimeSpan.Zero => T.DischargeLimitReached,
            EstimateKind.UntilEmpty => timeLeft(Duration(estimate.Time)),
            _ => timeToFull(Duration(estimate.Time)),
        };
    }

    public static string Connection(MonitorState state) => state.Connection switch
    {
        ConnectionStatus.NotConfigured => T.NotConfigured,
        ConnectionStatus.Connecting => T.Connecting,
        ConnectionStatus.Online => state.LastUpdated is { } t ? T.UpdatedAt(t) : T.Online,
        ConnectionStatus.Stale => state.LastUpdated is { } t ? T.NoResponseDataFrom(t) : T.NoResponse,
        ConnectionStatus.Offline => state.LastUpdated is { } t ? T.OfflineSince(t) : T.Offline,
        _ => "",
    };

    /// <summary>
    /// Requests of the last poll and how long each took as a whole: "ES.GetStatus 0.31 s · Bat.GetStatus 0.35 s",
    /// "ES.GetStatus 10.4 s (2 attempts)", "Bat.GetStatus: no reply"; empty before the first poll.
    /// </summary>
    public static string Requests(MonitorState state) =>
        string.Join(" · ", state.LastCalls.Select(call =>
        {
            if (!call.Success) return $"{call.Method}: {T.NoReply}";

            var text = $"{call.Method} {Seconds(call.TotalTime.TotalSeconds)}";
            return call.AttemptsSent > 1 ? $"{text} ({T.Attempts(call.AttemptsSent)})" : text;
        }));

    /// <summary>"0.31 s", "10.4 s", "25 s".</summary>
    public static string Seconds(double seconds)
    {
        var format = seconds < 1 ? "0.00" : seconds < 20 ? "0.0" : "0";
        return $"{seconds.ToString(format, CultureInfo.InvariantCulture)} {T.Seconds}";
    }

    /// <summary>Tray icon tooltip (Windows truncates it to 127 characters).</summary>
    public static string Tooltip(MonitorState state)
    {
        string text;
        if (!state.HasData)
        {
            text = $"Marstek: {Connection(state).ToLower(CultureInfo.CurrentCulture)}";
        }
        else
        {
            var head = $"Marstek: {Soc(state)}";
            var trend = Trend(state);
            if (trend.Length > 0) head += $", {trend}";
            var batteryPower = state.Connection == ConnectionStatus.Online ? BatteryPower(state) : "";
            if (batteryPower.Length > 0) head += $" {batteryPower}";
            var estimate = FormatEstimate(state, T.TooltipTimeLeft, T.TooltipTimeToFull);
            if (estimate.Length > 0) head += $", {estimate.ToLower(CultureInfo.CurrentCulture)}";

            var lines = new List<string> { head };
            var energy = Energy(state);
            if (energy.Length > 0) lines.Add(energy);
            var powers = Powers(state);
            if (powers.Length > 0) lines.Add(powers);
            if (state.Connection != ConnectionStatus.Online) lines.Add(Connection(state));
            text = string.Join("\n", lines);
        }

        return text.Length <= 127 ? text : text[..127];
    }

    public static string AlertTitle(Alert alert) => alert.Kind switch
    {
        AlertKind.LowCharge => T.LowChargeTitle(alert.Soc ?? 0),
        AlertKind.CriticalCharge => T.CriticalChargeTitle(alert.Soc ?? 0),
        _ => T.ConnectionLostTitle,
    };

    public static string AlertMessage(Alert alert) => alert.Kind switch
    {
        AlertKind.LowCharge => T.LowChargeMessage(alert.ThresholdPercent ?? 0),
        AlertKind.CriticalCharge => T.CriticalChargeMessage(alert.ThresholdPercent ?? 0),
        _ => T.ConnectionLostMessage(alert.LastSeen),
    };

    private static string Number(double value) =>
        value.ToString("0", CultureInfo.InvariantCulture); // "4454", no group separator that could be mistaken for a decimal
}

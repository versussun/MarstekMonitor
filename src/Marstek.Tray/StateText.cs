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

    /// <summary>Power line for the tray tooltip.</summary>
    public static string Powers(MonitorState state) =>
        state.HasPowerData ? T.TooltipPowers(Power(state.ConsumptionW), Power(state.ChargeInputW)) : "";

    public static string Connection(MonitorState state) => state.Connection switch
    {
        ConnectionStatus.NotConfigured => T.NotConfigured,
        ConnectionStatus.Connecting => T.Connecting,
        ConnectionStatus.Online => state.LastUpdated is { } t ? T.UpdatedAt(t) : T.Online,
        ConnectionStatus.Stale => state.LastUpdated is { } t ? T.NoResponseDataFrom(t) : T.NoResponse,
        ConnectionStatus.Offline => state.LastUpdated is { } t ? T.OfflineSince(t) : T.Offline,
        _ => "",
    };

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
            var trend = Trend(state.Trend);
            if (trend.Length > 0) head += $", {trend}";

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

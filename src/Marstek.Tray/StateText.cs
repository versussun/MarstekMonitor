using System.Globalization;
using Marstek.Core.Monitoring;

namespace Marstek.Tray;

/// <summary>Texts for the tray tooltip and the window.</summary>
internal static class StateText
{
    public static string Soc(MonitorState state) =>
        state.Soc is { } soc ? $"{soc:0} %" : "—";

    public static string Trend(ChargeTrend trend) => trend switch
    {
        ChargeTrend.Charging => "charging",
        ChargeTrend.Discharging => "discharging",
        ChargeTrend.Idle => "idle",
        _ => "",
    };

    public static string Energy(MonitorState state)
    {
        var parts = new List<string>();
        if (state.RemainingWh is { } remaining && state.RatedWh is { } rated)
            parts.Add($"{Number(remaining)} of {Number(rated)} Wh");
        if (state.TemperatureC is { } temperature)
            parts.Add($"{temperature:0} °C");
        return string.Join(" · ", parts);
    }

    /// <summary>Power for display: "173 W", or a dash if the firmware did not send it.</summary>
    public static string Power(double? watts) =>
        watts is { } w ? $"{Number(w)} W" : "—";

    /// <summary>Power line for the tray tooltip.</summary>
    public static string Powers(MonitorState state) =>
        state.HasPowerData
            ? $"Consumption {Power(state.ConsumptionW)} · charging {Power(state.ChargeInputW)}"
            : "";

    public static string Connection(MonitorState state) => state.Connection switch
    {
        ConnectionStatus.NotConfigured => "No battery selected",
        ConnectionStatus.Connecting => "Connecting…",
        ConnectionStatus.Online => state.LastUpdated is { } t ? $"Updated at {t:HH:mm:ss}" : "Online",
        ConnectionStatus.Stale => state.LastUpdated is { } t ? $"No response, data from {t:HH:mm}" : "No response",
        ConnectionStatus.Offline => state.LastUpdated is { } t ? $"Offline since {t:HH:mm}" : "No connection to the battery",
        _ => "",
    };

    /// <summary>Tray icon tooltip (Windows truncates it to 127 characters).</summary>
    public static string Tooltip(MonitorState state)
    {
        string text;
        if (!state.HasData)
        {
            text = $"Marstek: {Connection(state).ToLowerInvariant()}";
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

    private static string Number(double value) =>
        value.ToString("0", CultureInfo.InvariantCulture); // "4454", no group separator that could be mistaken for a decimal
}

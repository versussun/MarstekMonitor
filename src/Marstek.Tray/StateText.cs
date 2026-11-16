using System.Globalization;
using Marstek.Core.Monitoring;

namespace Marstek.Tray;

/// <summary>Тексты для подсказки в трее и окна.</summary>
internal static class StateText
{
    public static string Soc(MonitorState state) =>
        state.Soc is { } soc ? $"{soc:0} %" : "—";

    public static string Trend(ChargeTrend trend) => trend switch
    {
        ChargeTrend.Charging => "заряжается",
        ChargeTrend.Discharging => "разряжается",
        ChargeTrend.Idle => "в простое",
        _ => "",
    };

    public static string Energy(MonitorState state)
    {
        var parts = new List<string>();
        if (state.RemainingWh is { } remaining && state.RatedWh is { } rated)
            parts.Add($"{Number(remaining)} из {Number(rated)} Wh");
        if (state.TemperatureC is { } temperature)
            parts.Add($"{temperature:0} °C");
        return string.Join(" · ", parts);
    }

    public static string Connection(MonitorState state) => state.Connection switch
    {
        ConnectionStatus.NotConfigured => "Батарея не выбрана",
        ConnectionStatus.Connecting => "Подключение…",
        ConnectionStatus.Online => state.LastUpdated is { } t ? $"Обновлено в {t:HH:mm:ss}" : "На связи",
        ConnectionStatus.Stale => state.LastUpdated is { } t ? $"Нет ответа, данные от {t:HH:mm}" : "Нет ответа",
        ConnectionStatus.Offline => state.LastUpdated is { } t ? $"Нет связи с {t:HH:mm}" : "Нет связи с батареей",
        _ => "",
    };

    /// <summary>Подсказка значка в трее (Windows обрезает её до 127 символов).</summary>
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
            if (state.Connection != ConnectionStatus.Online) lines.Add(Connection(state));
            text = string.Join("\n", lines);
        }

        return text.Length <= 127 ? text : text[..127];
    }

    private static string Number(double value) =>
        value.ToString("0", CultureInfo.InvariantCulture); // «4454», без разделителя, который путается с дробью
}

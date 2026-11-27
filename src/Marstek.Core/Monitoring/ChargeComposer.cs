namespace Marstek.Core.Monitoring;

/// <param name="RemainingWhFresh">The remaining Wh was just read with Bat.GetStatus (see <see cref="MonitorState.RemainingWhFresh"/>).</param>
public sealed record ChargeReading(double? Soc, double? RemainingWh, double? RatedWh, double? TemperatureC, bool RemainingWhFresh);

/// <summary>
/// Combines the charge from ES.GetStatus (every poll) with the last Bat.GetStatus reply (now and then,
/// see <see cref="BatteryStatusSchedule"/>). ES.GetStatus has the percentage and the rated capacity but not
/// the exact remaining Wh or the temperature, so between Bat.GetStatus replies the remaining Wh is the last
/// exact value moved by the change of the percentage since then (1 % of 5120 Wh is 51.2 Wh).
/// </summary>
public sealed class ChargeComposer
{
    private BatteryStatus? _last;
    private double? _socAtLast;

    /// <param name="es">ES.GetStatus reply of this poll; null — it did not answer.</param>
    /// <param name="fresh">Bat.GetStatus reply of this poll; null — not requested or not answered.</param>
    public ChargeReading Compose(EsStatus? es, BatteryStatus? fresh)
    {
        if (fresh is not null)
        {
            _last = fresh;
            // The baseline for later polls is the percentage they will be compared with — ES's own.
            _socAtLast = es?.Soc ?? fresh.Soc;
        }

        var soc = es?.Soc ?? fresh?.Soc ?? _last?.Soc;
        var rated = _last?.RatedWh ?? es?.CapacityWh;

        var remaining = fresh?.RemainingWh;
        if (remaining is null && soc is { } percent && rated is { } ratedWh)
        {
            remaining = _last?.RemainingWh is { } lastWh && _socAtLast is { } socAtLast
                ? Math.Clamp(lastWh + (percent - socAtLast) * ratedWh / 100, 0, ratedWh)
                : percent * ratedWh / 100;
        }

        return new ChargeReading(soc, remaining, rated, _last?.TemperatureC, RemainingWhFresh: fresh?.RemainingWh is not null);
    }

    public void Reset()
    {
        _last = null;
        _socAtLast = null;
    }
}

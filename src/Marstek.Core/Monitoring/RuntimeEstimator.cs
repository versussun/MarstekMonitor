namespace Marstek.Core.Monitoring;

public enum EstimateKind
{
    /// <summary>Time until the battery reaches its discharge limit (100 % − DOD).</summary>
    UntilEmpty,

    /// <summary>Time until the battery is fully charged.</summary>
    UntilFull,
}

/// <param name="Time">Time left at the current power; zero — the discharge limit is already reached.</param>
/// <param name="PowerW">Smoothed battery power the estimate is based on, W (always positive).</param>
public sealed record RuntimeEstimate(EstimateKind Kind, TimeSpan Time, double PowerW);

/// <summary>Direction of the energy flow and the time estimate, both derived from power readings.</summary>
/// <param name="GridPresent">Whether the station runs on grid power; null — can't tell yet.</param>
public sealed record PowerReading(ChargeTrend Trend, RuntimeEstimate? Estimate, bool? GridPresent = null);

/// <summary>
/// Estimates how long the battery will last, or how long until it is full, from the power flows
/// of ES.GetStatus. The power is used rather than changes in remaining Wh: bat_capacity moves in
/// steps and lags behind, while the power reflects a change of load (a kettle, the grid back) at once.
/// The Wh trend is only needed to tell an outage from a grid bypass of the backup socket.
/// </summary>
public sealed class RuntimeEstimator
{
    private double? _smoothedW;

    /// <summary>Below this net power the battery counts as idle, W.</summary>
    public double IdleBelowW { get; init; } = 10;

    /// <summary>Weight of a new reading in the moving average.</summary>
    public double SmoothingFactor { get; init; } = 0.35;

    /// <summary>
    /// Readings that differ from the average by more than this share are taken as a real change
    /// (a kettle switched on, the grid back) and followed at once instead of being averaged in.
    /// </summary>
    public double SmoothWithinShare { get; init; } = 0.3;

    /// <summary>Returns null when the state has no power data (the caller falls back to the Wh trend).</summary>
    /// <param name="state">The new state; its Trend must still be the remaining-Wh trend.</param>
    /// <param name="dischargeDepthPercent">DOD set on the battery: it stops discharging at 100 − DOD %.</param>
    public PowerReading? Update(MonitorState state, int dischargeDepthPercent)
    {
        if (!state.HasPowerData)
        {
            _smoothedW = null;
            return null;
        }

        var (net, gridPresent) = NetBatteryPower(state);
        if (net is not { } power)
        {
            _smoothedW = null;
            return new PowerReading(ChargeTrend.Unknown, null, gridPresent);
        }

        var watts = Smooth(power);
        if (Math.Abs(watts) < IdleBelowW)
            return new PowerReading(ChargeTrend.Idle, null, gridPresent);

        var trend = watts > 0 ? ChargeTrend.Charging : ChargeTrend.Discharging;
        if (state.RemainingWh is not { } remainingWh || state.RatedWh is not { } ratedWh || ratedWh <= 0)
            return new PowerReading(trend, null, gridPresent);

        if (watts < 0)
        {
            var floorWh = ratedWh * (100 - Math.Clamp(dischargeDepthPercent, 0, 100)) / 100.0;
            var usableWh = Math.Max(0, remainingWh - floorWh);
            return new PowerReading(trend,
                new RuntimeEstimate(EstimateKind.UntilEmpty, TimeSpan.FromHours(usableWh / -watts), -watts), gridPresent);
        }

        var missingWh = ratedWh - remainingWh;
        return new PowerReading(trend, missingWh > 0
            ? new RuntimeEstimate(EstimateKind.UntilFull, TimeSpan.FromHours(missingWh / watts), watts)
            : null, gridPresent);
    }

    public void Reset() => _smoothedW = null;

    /// <summary>
    /// Net power into the battery, W: positive — charging, negative — discharging; null — not known yet.
    /// Also whether the grid is present (null — can't tell).
    /// </summary>
    private (double? Net, bool? GridPresent) NetBatteryPower(MonitorState state)
    {
        var grid = state.GridPowerW ?? 0;
        var solar = Math.Max(0, state.PvPowerW ?? 0);
        var backupLoad = Math.Max(0, state.OffGridPowerW ?? 0);

        // The grid port is working, so the grid is present and the backup socket runs straight from it.
        if (Math.Abs(grid) >= IdleBelowW)
            return (solar - grid, true);

        if (backupLoad < IdleBelowW)
            return (solar, null);

        // Only the backup socket draws power. The readings are the same whether the battery feeds it
        // (an outage) or the grid does (the battery is idle), so the remaining Wh decides:
        // it goes down only in the first case.
        return state.Trend switch
        {
            ChargeTrend.Discharging => (solar - backupLoad, false),
            ChargeTrend.Unknown => (null, null),
            _ => (solar, true), // consuming without discharging: the grid powers the socket
        };
    }

    private double Smooth(double power)
    {
        if (_smoothedW is { } average &&
            Math.Sign(average) == Math.Sign(power) &&
            Math.Abs(power - average) <= SmoothWithinShare * Math.Abs(average))
        {
            _smoothedW = average + SmoothingFactor * (power - average);
        }
        else
        {
            _smoothedW = power;
        }

        return _smoothedW.Value;
    }
}

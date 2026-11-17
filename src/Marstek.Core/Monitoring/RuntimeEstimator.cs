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
public sealed record PowerReading(ChargeTrend Trend, RuntimeEstimate? Estimate);

/// <summary>
/// Estimates how long the battery will last, or how long until it is full, from the power flows
/// of ES.GetStatus. The power is used rather than changes in remaining Wh: bat_capacity moves in
/// steps and lags behind, while the power reflects a change of load (a kettle, the grid back) at once.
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
    /// <param name="dischargeDepthPercent">DOD set on the battery: it stops discharging at 100 − DOD %.</param>
    public PowerReading? Update(MonitorState state, int dischargeDepthPercent)
    {
        if (state.BatteryPowerW is not { } power)
        {
            _smoothedW = null;
            return null;
        }

        var watts = Smooth(power);
        if (Math.Abs(watts) < IdleBelowW)
            return new PowerReading(ChargeTrend.Idle, null);

        var trend = watts > 0 ? ChargeTrend.Charging : ChargeTrend.Discharging;
        if (state.RemainingWh is not { } remainingWh || state.RatedWh is not { } ratedWh || ratedWh <= 0)
            return new PowerReading(trend, null);

        if (watts < 0)
        {
            var floorWh = ratedWh * (100 - Math.Clamp(dischargeDepthPercent, 0, 100)) / 100.0;
            var usableWh = Math.Max(0, remainingWh - floorWh);
            return new PowerReading(trend, new RuntimeEstimate(EstimateKind.UntilEmpty, TimeSpan.FromHours(usableWh / -watts), -watts));
        }

        var missingWh = ratedWh - remainingWh;
        return new PowerReading(trend, missingWh > 0
            ? new RuntimeEstimate(EstimateKind.UntilFull, TimeSpan.FromHours(missingWh / watts), watts)
            : null);
    }

    public void Reset() => _smoothedW = null;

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

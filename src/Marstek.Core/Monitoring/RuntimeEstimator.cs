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
/// <param name="GridPresent">Whether the station runs on grid power; null — nothing flows, can't tell.</param>
/// <param name="BatteryPowerW">Smoothed net battery power, W: positive — charging, negative — discharging.</param>
public sealed record PowerReading(ChargeTrend Trend, RuntimeEstimate? Estimate, bool? GridPresent = null, double? BatteryPowerW = null);

/// <summary>
/// Estimates how long the battery will last, or how long until it is full, from the power flows
/// of ES.GetStatus. The power is used rather than changes in remaining Wh: bat_capacity moves in
/// steps and lags behind, while the power reflects a change of load (a kettle, the grid back) at once.
/// The remaining Wh is only needed to tell an outage from a grid bypass of the backup socket.
/// </summary>
public sealed class RuntimeEstimator
{
    private double? _smoothedW;

    // Outage or grid bypass, when only the backup socket draws power (see NetBatteryPower).
    private bool _socketOnGrid = true;
    private double? _referenceWh;
    private double _expectedDrainWh;
    private DateTime? _lastAt;

    /// <summary>A drop of the remaining Wh that proves the battery feeds the backup socket (an outage).</summary>
    public double OutageDropWh { get; init; } = 5;

    /// <summary>
    /// Energy the backup socket must draw without the remaining Wh going down before it counts as
    /// running from the grid, Wh. ~15 Wh is about 6 minutes at 150 W.
    /// </summary>
    public double GridProofWh { get; init; } = 15;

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
            Reset();
            return null;
        }

        var (power, gridPresent) = NetBatteryPower(state);
        var watts = Smooth(power);
        if (Math.Abs(watts) < IdleBelowW)
            return new PowerReading(ChargeTrend.Idle, null, gridPresent, 0);

        var trend = watts > 0 ? ChargeTrend.Charging : ChargeTrend.Discharging;
        if (state.RemainingWh is not { } remainingWh || state.RatedWh is not { } ratedWh || ratedWh <= 0)
            return new PowerReading(trend, null, gridPresent, watts);

        if (watts < 0)
        {
            var floorWh = ratedWh * (100 - Math.Clamp(dischargeDepthPercent, 0, 100)) / 100.0;
            var usableWh = Math.Max(0, remainingWh - floorWh);
            return new PowerReading(trend,
                new RuntimeEstimate(EstimateKind.UntilEmpty, TimeSpan.FromHours(usableWh / -watts), -watts), gridPresent, watts);
        }

        var missingWh = ratedWh - remainingWh;
        return new PowerReading(trend, missingWh > 0
            ? new RuntimeEstimate(EstimateKind.UntilFull, TimeSpan.FromHours(missingWh / watts), watts)
            : null, gridPresent, watts);
    }

    /// <summary>
    /// Only the backup socket draws power and nothing flows through the grid port: an outage and
    /// the grid powering the socket read the same, and only the exact remaining Wh tells them apart.
    /// </summary>
    public bool OnlyBackupSocketDraws(double? gridPowerW, double? offGridPowerW) =>
        Math.Abs(gridPowerW ?? 0) < IdleBelowW && Math.Max(0, offGridPowerW ?? 0) >= IdleBelowW;

    /// <summary>Whether there is a reference Wh to compare the next fresh reading with.</summary>
    public bool HasReference => _referenceWh is not null;

    public void Reset()
    {
        _smoothedW = null;
        _socketOnGrid = true;
        _referenceWh = null;
        _expectedDrainWh = 0;
        _lastAt = null;
    }

    /// <summary>
    /// Net power into the battery, W: positive — charging, negative — discharging,
    /// and whether the grid is present (null — nothing flows, can't tell).
    /// </summary>
    private (double Net, bool? GridPresent) NetBatteryPower(MonitorState state)
    {
        var grid = state.GridPowerW ?? 0;
        var solar = Math.Max(0, state.PvPowerW ?? 0);
        var backupLoad = Math.Max(0, state.OffGridPowerW ?? 0);

        var now = state.LastUpdated ?? DateTime.Now;
        var elapsedHours = _lastAt is { } last ? Math.Clamp((now - last).TotalHours, 0, 0.1) : 0;
        _lastAt = now;

        // The grid port is working, so the grid is present and the backup socket runs straight from it.
        if (Math.Abs(grid) >= IdleBelowW)
        {
            _socketOnGrid = true;
            _referenceWh = null;
            return (solar - grid, true);
        }

        if (backupLoad < IdleBelowW)
        {
            _referenceWh = null;
            return (solar, null);
        }

        // Only the backup socket draws power. The readings are the same whether the battery feeds it
        // (an outage) or the grid does (the battery is idle). Assume the grid — it is the usual case —
        // until the remaining Wh goes down; switch back once the socket has drawn enough energy
        // without the battery going down.
        if (_referenceWh is not null)
            _expectedDrainWh += backupLoad * elapsedHours;

        // A carried-over Wh can't go down, so comparing it would soon "prove" the grid during an outage.
        if (state.RemainingWh is { } wh && state.RemainingWhFresh)
        {
            if (_referenceWh is not { } reference)
            {
                _referenceWh = wh;
                _expectedDrainWh = 0;
            }
            else
            {
                if (reference - wh >= OutageDropWh)
                {
                    _socketOnGrid = false;
                    _referenceWh = wh;
                    _expectedDrainWh = 0;
                }
                else if (wh > reference || _expectedDrainWh >= GridProofWh)
                {
                    _socketOnGrid = true;
                    _referenceWh = wh;
                    _expectedDrainWh = 0;
                }
            }
        }

        return _socketOnGrid ? (solar, true) : (solar - backupLoad, false);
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

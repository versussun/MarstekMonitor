namespace Marstek.Core.Monitoring;

/// <summary>
/// Determines whether the battery is charging or discharging from changes in remaining Wh.
/// Needed because Venus E V3 firmware 150 does not report bat_power.
/// </summary>
/// <param name="minDeltaWh">A change considered real rather than noise.</param>
/// <param name="idleAfter">How long without changes before the battery is considered idle.</param>
public sealed class TrendTracker(double minDeltaWh = 5, TimeSpan? idleAfter = null)
{
    private readonly TimeSpan _idleAfter = idleAfter ?? TimeSpan.FromMinutes(10);
    private double? _referenceWh;
    private DateTime _referenceTime;

    public ChargeTrend Trend { get; private set; } = ChargeTrend.Unknown;

    public ChargeTrend Update(double? remainingWh, DateTime now)
    {
        if (remainingWh is not { } wh)
            return Trend;

        if (_referenceWh is not { } reference)
        {
            _referenceWh = wh;
            _referenceTime = now;
            return Trend;
        }

        // The reference point only moves on a noticeable change,
        // so a slow discharge accumulates over several polls and is still detected.
        var delta = wh - reference;
        if (Math.Abs(delta) >= minDeltaWh)
        {
            Trend = delta > 0 ? ChargeTrend.Charging : ChargeTrend.Discharging;
            _referenceWh = wh;
            _referenceTime = now;
        }
        else if (now - _referenceTime >= _idleAfter)
        {
            Trend = ChargeTrend.Idle;
        }

        return Trend;
    }

    public void Reset()
    {
        _referenceWh = null;
        Trend = ChargeTrend.Unknown;
    }
}

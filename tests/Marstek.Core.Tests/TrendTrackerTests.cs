using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class TrendTrackerTests
{
    private static readonly DateTime T0 = new(2026, 11, 16, 12, 0, 0);

    [Fact]
    public void Unknown_until_there_is_a_change_or_idle_timeout()
    {
        var tracker = new TrendTracker(minDeltaWh: 5, idleAfter: TimeSpan.FromMinutes(10));

        Assert.Equal(ChargeTrend.Unknown, tracker.Update(5000, T0));
        Assert.Equal(ChargeTrend.Unknown, tracker.Update(5000, T0.AddMinutes(5)));
        Assert.Equal(ChargeTrend.Idle, tracker.Update(5000, T0.AddMinutes(10)));
    }

    [Fact]
    public void Slow_discharge_accumulates_across_polls()
    {
        var tracker = new TrendTracker(minDeltaWh: 5);

        tracker.Update(5000, T0);
        Assert.Equal(ChargeTrend.Unknown, tracker.Update(4998, T0.AddMinutes(1)));
        Assert.Equal(ChargeTrend.Unknown, tracker.Update(4996, T0.AddMinutes(2)));
        Assert.Equal(ChargeTrend.Discharging, tracker.Update(4994, T0.AddMinutes(3)));
    }

    [Fact]
    public void Switches_to_charging_and_then_idle()
    {
        var tracker = new TrendTracker(minDeltaWh: 5, idleAfter: TimeSpan.FromMinutes(10));

        tracker.Update(3000, T0);
        Assert.Equal(ChargeTrend.Charging, tracker.Update(3020, T0.AddMinutes(1)));
        Assert.Equal(ChargeTrend.Charging, tracker.Update(3021, T0.AddMinutes(5)));
        Assert.Equal(ChargeTrend.Idle, tracker.Update(3021, T0.AddMinutes(11)));
    }

    [Fact]
    public void Missing_value_keeps_previous_trend()
    {
        var tracker = new TrendTracker(minDeltaWh: 5);
        tracker.Update(3000, T0);
        tracker.Update(2980, T0.AddMinutes(1));
        Assert.Equal(ChargeTrend.Discharging, tracker.Update(null, T0.AddMinutes(2)));
    }
}

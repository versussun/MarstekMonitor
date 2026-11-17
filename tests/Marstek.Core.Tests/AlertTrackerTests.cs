using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class AlertTrackerTests
{
    private static readonly DateTime T0 = new(2026, 11, 16, 12, 0, 0);

    private static MonitorState Online(double soc) =>
        new(ConnectionStatus.Online, soc, null, null, null, ChargeTrend.Discharging, T0, null);

    private static MonitorState Offline(DateTime? lastUpdated = null) =>
        new(ConnectionStatus.Offline, 50, null, null, null, ChargeTrend.Unknown, lastUpdated, "timeout");

    [Fact]
    public void Low_alert_fires_once_when_crossing_threshold()
    {
        var tracker = new AlertTracker { LowPercent = 20, CriticalPercent = 10 };

        Assert.Null(tracker.Evaluate(Online(25), T0));
        Assert.Equal(AlertKind.LowCharge, tracker.Evaluate(Online(20), T0)?.Kind);
        Assert.Null(tracker.Evaluate(Online(19), T0));
        Assert.Null(tracker.Evaluate(Online(21), T0)); // hovering around the threshold — no repeats
        Assert.Null(tracker.Evaluate(Online(19), T0));
    }

    [Fact]
    public void Low_alert_rearms_only_above_threshold_plus_hysteresis()
    {
        var tracker = new AlertTracker { LowPercent = 20, CriticalPercent = 0, HysteresisPercent = 5 };

        Assert.NotNull(tracker.Evaluate(Online(18), T0));
        Assert.Null(tracker.Evaluate(Online(24), T0));
        Assert.Null(tracker.Evaluate(Online(19), T0));

        Assert.Null(tracker.Evaluate(Online(25), T0)); // re-armed
        Assert.Equal(AlertKind.LowCharge, tracker.Evaluate(Online(20), T0)?.Kind);
    }

    [Fact]
    public void Critical_alert_fires_after_low_and_suppresses_low_when_jumping_straight_down()
    {
        var tracker = new AlertTracker { LowPercent = 20, CriticalPercent = 10 };

        Assert.Equal(AlertKind.LowCharge, tracker.Evaluate(Online(15), T0)?.Kind);
        Assert.Equal(AlertKind.CriticalCharge, tracker.Evaluate(Online(9), T0)?.Kind);
        Assert.Null(tracker.Evaluate(Online(8), T0));

        var fresh = new AlertTracker { LowPercent = 20, CriticalPercent = 10 };
        Assert.Equal(AlertKind.CriticalCharge, fresh.Evaluate(Online(5), T0)?.Kind);
        Assert.Null(fresh.Evaluate(Online(12), T0));
    }

    [Fact]
    public void Disabled_thresholds_never_fire()
    {
        var tracker = new AlertTracker { LowPercent = 0, CriticalPercent = 0 };
        Assert.Null(tracker.Evaluate(Online(1), T0));
    }

    [Fact]
    public void Connection_lost_fires_after_delay_once_and_rearms_when_online()
    {
        var tracker = new AlertTracker { ConnectionLostAfter = TimeSpan.FromMinutes(5) };

        Assert.Null(tracker.Evaluate(Offline(T0), T0));
        Assert.Null(tracker.Evaluate(Offline(T0), T0.AddMinutes(4)));
        Assert.Equal(AlertKind.ConnectionLost, tracker.Evaluate(Offline(T0), T0.AddMinutes(5))?.Kind);
        Assert.Null(tracker.Evaluate(Offline(T0), T0.AddMinutes(30)));

        Assert.Null(tracker.Evaluate(Online(80), T0.AddMinutes(31)));
        Assert.Null(tracker.Evaluate(Offline(T0), T0.AddMinutes(32)));
        Assert.Equal(AlertKind.ConnectionLost, tracker.Evaluate(Offline(T0), T0.AddMinutes(37))?.Kind);
    }

    [Fact]
    public void Alerts_carry_the_values_the_ui_needs_for_its_text()
    {
        var tracker = new AlertTracker { LowPercent = 20, CriticalPercent = 10, ConnectionLostAfter = TimeSpan.Zero };

        Assert.Equal(new Alert(AlertKind.LowCharge, 18, 20), tracker.Evaluate(Online(18), T0));
        Assert.Equal(new Alert(AlertKind.CriticalCharge, 7, 10), tracker.Evaluate(Online(7), T0));
        Assert.Equal(new Alert(AlertKind.ConnectionLost, LastSeen: T0), tracker.Evaluate(Offline(T0), T0.AddMinutes(1)));
    }

    [Fact]
    public void Stale_data_does_not_trigger_charge_alerts()
    {
        var tracker = new AlertTracker { LowPercent = 20 };
        var stale = Online(10) with { Connection = ConnectionStatus.Stale };
        Assert.Null(tracker.Evaluate(stale, T0));
    }
}

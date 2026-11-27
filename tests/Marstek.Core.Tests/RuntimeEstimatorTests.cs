using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class RuntimeEstimatorTests
{
    private const int DefaultDod = 88; // the battery stops at 12 %
    private static readonly DateTime T0 = new(2026, 11, 17, 12, 0, 0);

    private static MonitorState State(double remainingWh, double? offGrid = null, double? grid = null, double minutes = 0) =>
        new MonitorState(ConnectionStatus.Online, remainingWh / 5120 * 100, remainingWh, 5120, 24,
            ChargeTrend.Unknown, T0.AddMinutes(minutes), null)
        {
            OffGridPowerW = offGrid,
            GridPowerW = grid,
            PvPowerW = offGrid is null && grid is null ? null : 0,
        };

    [Fact]
    public void Backup_socket_alone_is_taken_as_grid_power_at_once()
    {
        // Real reading 15:35: full, grid present, backup socket 177 W, ongrid 0.
        var reading = new RuntimeEstimator().Update(State(5120, offGrid: 177, grid: 0), DefaultDod);

        Assert.True(reading?.GridPresent);
        Assert.Equal(ChargeTrend.Idle, reading?.Trend);
        Assert.Equal(0, reading?.BatteryPowerW);
        Assert.Null(reading?.Estimate);
    }

    [Fact]
    public void Falling_remaining_wh_means_an_outage()
    {
        var estimator = new RuntimeEstimator();

        estimator.Update(State(4459, offGrid: 173, grid: 0, minutes: 0), DefaultDod);
        var outage = estimator.Update(State(4454, offGrid: 173, grid: 0, minutes: 2), DefaultDod);

        Assert.False(outage?.GridPresent);
        Assert.Equal(ChargeTrend.Discharging, outage?.Trend);
        Assert.Equal(-173, outage!.BatteryPowerW!.Value, precision: 3);
        // (4454 − 12 % of 5120) / 173 W ≈ 22.2 h
        Assert.Equal((4454 - 614.4) / 173, outage.Estimate!.Time.TotalHours, precision: 3);
    }

    [Fact]
    public void Steady_remaining_wh_with_enough_drawn_confirms_the_grid_after_an_outage()
    {
        var estimator = new RuntimeEstimator();
        estimator.Update(State(4459, offGrid: 160, grid: 0, minutes: 0), DefaultDod);
        Assert.False(estimator.Update(State(4454, offGrid: 160, grid: 0, minutes: 2), DefaultDod)?.GridPresent);

        // The grid is back with a full-enough battery: the socket keeps drawing, the battery stays put.
        PowerReading? reading = null;
        for (var minute = 3; minute <= 9; minute++)
            reading = estimator.Update(State(4454, offGrid: 160, grid: 0, minutes: minute), DefaultDod);

        // 160 W for 7 minutes ≈ 18.7 Wh drawn, nothing taken from the battery.
        Assert.True(reading?.GridPresent);
        Assert.Equal(ChargeTrend.Idle, reading?.Trend);
    }

    [Fact]
    public void A_slow_outage_is_not_mistaken_for_the_grid()
    {
        var estimator = new RuntimeEstimator();
        estimator.Update(State(3000, offGrid: 30, grid: 0, minutes: 0), DefaultDod);

        // 30 W: the battery loses 5 Wh every 10 minutes, well before 15 Wh are drawn.
        PowerReading? reading = null;
        for (var step = 1; step <= 6; step++)
            reading = estimator.Update(State(3000 - 5 * step, offGrid: 30, grid: 0, minutes: 10 * step), DefaultDod);

        Assert.False(reading?.GridPresent);
        Assert.Equal(ChargeTrend.Discharging, reading?.Trend);
    }

    [Fact]
    public void Charging_from_the_grid_lasts_until_full_and_ignores_the_bypassed_load()
    {
        // Charging with ~150 W on the backup socket: ongrid is negative and does not include the socket load.
        var reading = new RuntimeEstimator().Update(State(2150, offGrid: 150, grid: -1483), DefaultDod);

        Assert.Equal(ChargeTrend.Charging, reading?.Trend);
        Assert.True(reading?.GridPresent);
        Assert.Equal(1483, reading!.BatteryPowerW!.Value, precision: 3);
        Assert.Equal(EstimateKind.UntilFull, reading.Estimate?.Kind);
        Assert.Equal((5120 - 2150) / 1483.0, reading.Estimate!.Time.TotalHours, precision: 3);
    }

    [Fact]
    public void Feeding_the_house_is_discharging()
    {
        var reading = new RuntimeEstimator().Update(State(4000, offGrid: 0, grid: 300), DefaultDod);

        Assert.Equal(ChargeTrend.Discharging, reading?.Trend);
        Assert.Equal(300, reading!.Estimate!.PowerW, precision: 3);
    }

    [Fact]
    public void At_the_dod_limit_the_time_left_is_zero()
    {
        var estimator = new RuntimeEstimator();
        estimator.Update(State(605, offGrid: 173, grid: 0, minutes: 0), DefaultDod);
        var reading = estimator.Update(State(600, offGrid: 173, grid: 0, minutes: 2), DefaultDod);

        Assert.Equal(TimeSpan.Zero, reading?.Estimate?.Time);
    }

    [Fact]
    public void A_full_battery_has_no_charging_estimate()
    {
        var reading = new RuntimeEstimator().Update(State(5120, offGrid: 0, grid: -40), DefaultDod);

        Assert.Equal(ChargeTrend.Charging, reading?.Trend);
        Assert.Null(reading?.Estimate);
    }

    [Fact]
    public void Nothing_flowing_is_idle()
    {
        var reading = new RuntimeEstimator().Update(State(4454, offGrid: 4, grid: 0), DefaultDod);

        Assert.Equal(ChargeTrend.Idle, reading?.Trend);
        Assert.Null(reading?.GridPresent);
        Assert.Null(reading?.Estimate);
    }

    [Fact]
    public void Without_power_data_there_is_no_reading()
    {
        Assert.Null(new RuntimeEstimator().Update(State(4454), DefaultDod));
    }

    [Fact]
    public void Small_fluctuations_are_averaged_but_real_changes_are_followed_at_once()
    {
        var estimator = new RuntimeEstimator { SmoothingFactor = 0.5 };

        // Feeding the house through the grid port, so no outage detection is involved.
        estimator.Update(State(4454, offGrid: 0, grid: 170), DefaultDod);
        var jitter = estimator.Update(State(4454, offGrid: 0, grid: 190), DefaultDod);
        Assert.Equal(180, jitter!.Estimate!.PowerW, precision: 3);

        var kettle = estimator.Update(State(4454, offGrid: 0, grid: 2000), DefaultDod);
        Assert.Equal(2000, kettle!.Estimate!.PowerW, precision: 3);

        var off = estimator.Update(State(4454, offGrid: 0, grid: 0), DefaultDod);
        Assert.Equal(ChargeTrend.Idle, off!.Trend);
    }

    [Fact]
    public void A_carried_over_wh_does_not_prove_the_grid_during_an_outage()
    {
        var estimator = new RuntimeEstimator();
        estimator.Update(State(3005, offGrid: 173, grid: 0, minutes: 0), DefaultDod);
        Assert.False(estimator.Update(State(3000, offGrid: 173, grid: 0, minutes: 2), DefaultDod)?.GridPresent);

        // Bat.GetStatus is not asked every poll: the Wh stays put although ~29 Wh were drawn.
        PowerReading? reading = null;
        for (var minute = 3; minute <= 12; minute++)
            reading = estimator.Update(State(3000, offGrid: 173, grid: 0, minutes: minute) with { RemainingWhFresh = false }, DefaultDod);

        Assert.False(reading?.GridPresent);
        Assert.Equal(ChargeTrend.Discharging, reading?.Trend);
    }

    [Fact]
    public void An_outage_is_noticed_at_the_next_fresh_reading()
    {
        var estimator = new RuntimeEstimator();
        const double load = 226;

        // Grid until minute 2, then the battery feeds the socket. Exact Wh only every 5 minutes.
        PowerReading? reading = null;
        for (var minute = 0; minute <= 5; minute++)
        {
            var wh = 4454 - Math.Max(0, minute - 2) * load / 60;
            var fresh = minute % 5 == 0;
            reading = estimator.Update(State(fresh ? wh : 4454, offGrid: load, grid: 0, minutes: minute) with { RemainingWhFresh = fresh }, DefaultDod);

            if (minute < 5) Assert.True(reading?.GridPresent);
        }

        // Minute 5: 3 minutes at 226 W ≈ 11 Wh down.
        Assert.False(reading?.GridPresent);
        Assert.Equal(ChargeTrend.Discharging, reading?.Trend);
    }

    [Fact]
    public void Grid_coming_back_is_followed_at_once()
    {
        var estimator = new RuntimeEstimator();
        estimator.Update(State(3005, offGrid: 173, grid: 0, minutes: 0), DefaultDod);
        Assert.False(estimator.Update(State(3000, offGrid: 173, grid: 0, minutes: 2), DefaultDod)?.GridPresent);

        var gridBack = estimator.Update(State(3000, offGrid: 173, grid: -1500, minutes: 3), DefaultDod);

        Assert.True(gridBack?.GridPresent);
        Assert.Equal(ChargeTrend.Charging, gridBack?.Trend);
        Assert.Equal(1500, gridBack!.Estimate!.PowerW, precision: 3);
    }
}

using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class RuntimeEstimatorTests
{
    private const int DefaultDod = 88; // the battery stops at 12 %

    /// <param name="whTrend">The remaining-Wh trend the monitor passes in.</param>
    private static MonitorState State(
        double remainingWh, double? offGrid = null, double? grid = null, ChargeTrend whTrend = ChargeTrend.Unknown) =>
        new MonitorState(ConnectionStatus.Online, remainingWh / 5120 * 100, remainingWh, 5120, 24, whTrend, DateTime.Now, null)
        {
            OffGridPowerW = offGrid,
            GridPowerW = grid,
            PvPowerW = offGrid is null && grid is null ? null : 0,
        };

    [Fact]
    public void Outage_lasts_until_the_dod_limit_at_the_backup_socket_load()
    {
        // Real reading during an outage: 87 % (4454 Wh), backup socket 173 W, remaining Wh going down.
        var reading = new RuntimeEstimator().Update(State(4454, offGrid: 173, grid: 0, ChargeTrend.Discharging), DefaultDod);

        Assert.Equal(ChargeTrend.Discharging, reading?.Trend);
        Assert.False(reading?.GridPresent);
        Assert.Equal(EstimateKind.UntilEmpty, reading?.Estimate?.Kind);
        // (4454 − 12 % of 5120) / 173 W ≈ 22.2 h
        Assert.Equal((4454 - 614.4) / 173, reading!.Estimate!.Time.TotalHours, precision: 3);
    }

    [Fact]
    public void Backup_socket_on_grid_bypass_is_not_discharging()
    {
        // Real reading 13:44, grid present: full, backup socket ~157 W, ongrid 0, remaining Wh unchanged for minutes.
        var reading = new RuntimeEstimator().Update(State(5120, offGrid: 157, grid: 0, ChargeTrend.Idle), DefaultDod);

        Assert.Equal(ChargeTrend.Idle, reading?.Trend);
        Assert.True(reading?.GridPresent);
        Assert.Null(reading?.Estimate);
    }

    [Fact]
    public void Backup_socket_alone_is_undecided_until_the_remaining_wh_moves()
    {
        var reading = new RuntimeEstimator().Update(State(5120, offGrid: 157, grid: 0, ChargeTrend.Unknown), DefaultDod);

        Assert.Equal(ChargeTrend.Unknown, reading?.Trend);
        Assert.Null(reading?.GridPresent);
        Assert.Null(reading?.Estimate);
    }

    [Fact]
    public void Charging_from_the_grid_lasts_until_full_and_ignores_the_bypassed_load()
    {
        // Charging with ~150 W on the backup socket: ongrid is negative and does not include the socket load.
        var reading = new RuntimeEstimator().Update(State(2150, offGrid: 150, grid: -1483, ChargeTrend.Discharging), DefaultDod);

        Assert.Equal(ChargeTrend.Charging, reading?.Trend);
        Assert.True(reading?.GridPresent);
        Assert.Equal(EstimateKind.UntilFull, reading?.Estimate?.Kind);
        Assert.Equal(1483, reading!.Estimate!.PowerW, precision: 3);
        Assert.Equal((5120 - 2150) / 1483.0, reading.Estimate.Time.TotalHours, precision: 3);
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
        var reading = new RuntimeEstimator().Update(State(600, offGrid: 173, grid: 0, ChargeTrend.Discharging), DefaultDod);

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
        const ChargeTrend outage = ChargeTrend.Discharging;

        estimator.Update(State(4454, offGrid: 170, grid: 0, outage), DefaultDod);
        var jitter = estimator.Update(State(4454, offGrid: 190, grid: 0, outage), DefaultDod);
        Assert.Equal(180, jitter!.Estimate!.PowerW, precision: 3);

        var kettle = estimator.Update(State(4454, offGrid: 2000, grid: 0, outage), DefaultDod);
        Assert.Equal(2000, kettle!.Estimate!.PowerW, precision: 3);

        var off = estimator.Update(State(4454, offGrid: 0, grid: 0, outage), DefaultDod);
        Assert.Equal(ChargeTrend.Idle, off!.Trend);
    }

    [Fact]
    public void Grid_coming_back_is_followed_at_once()
    {
        var estimator = new RuntimeEstimator();

        estimator.Update(State(3000, offGrid: 173, grid: 0, ChargeTrend.Discharging), DefaultDod);
        var gridBack = estimator.Update(State(3000, offGrid: 173, grid: -1500, ChargeTrend.Discharging), DefaultDod);

        Assert.Equal(ChargeTrend.Charging, gridBack?.Trend);
        Assert.Equal(1500, gridBack!.Estimate!.PowerW, precision: 3);
    }
}

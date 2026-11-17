using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class MonitorStateTests
{
    private static readonly MonitorState Base =
        new(ConnectionStatus.Online, 80, 4096, 5120, 24, ChargeTrend.Unknown, DateTime.Now, null);

    [Fact]
    public void Backup_socket_load_is_consumption()
    {
        // A real Venus E 3.0 (FW 150) reply during a grid outage: ongrid 0, offgrid 173.
        var state = Base with { OffGridPowerW = 173, GridPowerW = 0, PvPowerW = 0 };

        Assert.Equal(173, state.ConsumptionW);
        Assert.Equal(0, state.ChargeInputW);
    }

    [Fact]
    public void Grid_import_is_charge_input()
    {
        var state = Base with { OffGridPowerW = 0, GridPowerW = 640, PvPowerW = 0 };

        Assert.Equal(640, state.ChargeInputW);
        Assert.Equal(0, state.ConsumptionW);
    }

    [Fact]
    public void Grid_export_counts_as_consumption()
    {
        var state = Base with { OffGridPowerW = 50, GridPowerW = -300 };

        Assert.Equal(350, state.ConsumptionW);
        Assert.Equal(0, state.ChargeInputW);
    }

    [Fact]
    public void Solar_adds_to_charge_input()
    {
        var state = Base with { GridPowerW = 200, PvPowerW = 150 };

        Assert.Equal(350, state.ChargeInputW);
    }

    [Fact]
    public void Backup_socket_load_passing_through_from_the_grid_is_not_charging()
    {
        var state = Base with { OffGridPowerW = 100, GridPowerW = 740, PvPowerW = 0 };

        Assert.Equal(100, state.ConsumptionW);
        Assert.Equal(640, state.ChargeInputW);
        Assert.Equal(640, state.BatteryPowerW);
    }

    [Fact]
    public void Discharging_battery_power_is_negative()
    {
        var state = Base with { OffGridPowerW = 173, GridPowerW = 0, PvPowerW = 0 };

        Assert.Equal(-173, state.BatteryPowerW);
    }

    [Fact]
    public void Without_es_data_powers_are_unknown()
    {
        Assert.False(Base.HasPowerData);
        Assert.Null(Base.ConsumptionW);
        Assert.Null(Base.ChargeInputW);
        Assert.Null(Base.BatteryPowerW);
    }
}

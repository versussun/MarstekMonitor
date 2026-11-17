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
    public void Negative_grid_power_is_charging_not_consumption()
    {
        // Charging from the grid with ~150 W on the backup socket: the app used to show 1633 W of consumption.
        var state = Base with { OffGridPowerW = 150, GridPowerW = -1483, PvPowerW = 0 };

        Assert.Equal(1483, state.ChargeInputW);
        Assert.Equal(150, state.ConsumptionW);
    }

    [Fact]
    public void Power_fed_into_the_house_counts_as_consumption()
    {
        var state = Base with { OffGridPowerW = 50, GridPowerW = 300 };

        Assert.Equal(350, state.ConsumptionW);
        Assert.Equal(0, state.ChargeInputW);
    }

    [Fact]
    public void Solar_adds_to_charge_input()
    {
        var state = Base with { GridPowerW = -200, PvPowerW = 150 };

        Assert.Equal(350, state.ChargeInputW);
    }

    [Fact]
    public void On_grid_power_the_input_includes_the_load_the_grid_powers_directly()
    {
        // Real reading 13:44: full, grid present, backup socket 157 W, battery not discharging.
        var state = Base with { OffGridPowerW = 157, GridPowerW = 0, PvPowerW = 0, GridPresent = true };

        Assert.Equal(157, state.InputW);
        Assert.Equal(157, state.ConsumptionW);
        Assert.Equal(0, state.ChargeInputW);
    }

    [Fact]
    public void While_charging_the_input_is_charging_plus_the_bypassed_load()
    {
        // 13:41: the app showed 1633 W — that is the total coming in from the grid.
        var state = Base with { OffGridPowerW = 150, GridPowerW = -1483, PvPowerW = 0, GridPresent = true };

        Assert.Equal(1633, state.InputW);
        Assert.Equal(150, state.ConsumptionW);
        Assert.Equal(1483, state.ChargeInputW);
    }

    [Fact]
    public void During_an_outage_nothing_comes_in()
    {
        var state = Base with { OffGridPowerW = 173, GridPowerW = 0, PvPowerW = 0, GridPresent = false };

        Assert.Equal(0, state.InputW);
    }

    [Fact]
    public void Input_is_unknown_until_it_is_clear_who_powers_the_backup_socket()
    {
        var state = Base with { OffGridPowerW = 157, GridPowerW = 0, PvPowerW = 0, GridPresent = null };

        Assert.Null(state.InputW);
    }

    [Fact]
    public void Without_es_data_powers_are_unknown()
    {
        Assert.False(Base.HasPowerData);
        Assert.Null(Base.ConsumptionW);
        Assert.Null(Base.ChargeInputW);
        Assert.Null(Base.InputW);
    }
}

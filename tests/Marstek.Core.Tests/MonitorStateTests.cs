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
    public void Without_es_data_powers_are_unknown()
    {
        Assert.False(Base.HasPowerData);
        Assert.Null(Base.ConsumptionW);
        Assert.Null(Base.ChargeInputW);
    }
}

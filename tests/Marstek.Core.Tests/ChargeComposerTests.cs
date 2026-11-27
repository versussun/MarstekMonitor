using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class ChargeComposerTests
{
    private static EsStatus Es(double soc) => new() { Soc = soc, CapacityWh = 5120, OnGridPowerW = 0, OffGridPowerW = 173 };

    private static BatteryStatus Bat(double soc, double remainingWh, double temperature = 24) =>
        new() { Soc = soc, RemainingWh = remainingWh, RatedWh = 5120, TemperatureC = temperature };

    [Fact]
    public void A_fresh_battery_reading_gives_the_exact_wh()
    {
        var reading = new ChargeComposer().Compose(Es(87), Bat(87, 4454));

        Assert.Equal(87, reading.Soc);
        Assert.Equal(4454, reading.RemainingWh);
        Assert.Equal(5120, reading.RatedWh);
        Assert.Equal(24, reading.TemperatureC);
        Assert.True(reading.RemainingWhFresh);
    }

    [Fact]
    public void Between_readings_the_wh_follows_the_percentage()
    {
        var composer = new ChargeComposer();
        composer.Compose(Es(87), Bat(87, 4454, temperature: 25));

        var same = composer.Compose(Es(87), fresh: null);
        Assert.Equal(4454, same.RemainingWh);
        Assert.Equal(25, same.TemperatureC);
        Assert.False(same.RemainingWhFresh);

        // Two percent down: 2 × 51.2 Wh.
        var lower = composer.Compose(Es(85), fresh: null);
        Assert.Equal(85, lower.Soc);
        Assert.Equal(4454 - 102.4, lower.RemainingWh!.Value, precision: 3);
        Assert.False(lower.RemainingWhFresh);
    }

    [Fact]
    public void The_baseline_is_the_es_percentage_even_if_the_battery_reading_rounds_differently()
    {
        var composer = new ChargeComposer();
        composer.Compose(Es(86), Bat(87, 4454));

        Assert.Equal(4454, composer.Compose(Es(86), fresh: null).RemainingWh);
    }

    [Fact]
    public void Without_any_battery_reading_the_wh_comes_from_the_percentage()
    {
        var reading = new ChargeComposer().Compose(Es(50), fresh: null);

        Assert.Equal(2560, reading.RemainingWh);
        Assert.Equal(5120, reading.RatedWh);
        Assert.Null(reading.TemperatureC);
        Assert.False(reading.RemainingWhFresh);
    }

    [Fact]
    public void When_es_does_not_answer_the_battery_reading_is_used()
    {
        var reading = new ChargeComposer().Compose(es: null, Bat(63, 3225));

        Assert.Equal(63, reading.Soc);
        Assert.Equal(3225, reading.RemainingWh);
        Assert.True(reading.RemainingWhFresh);
    }
}

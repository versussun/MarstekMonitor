namespace Marstek.Core.Tests;

/// <summary>Replies recorded from a real Venus E 3.0 (FW 150) with marstek probe.</summary>
public class ResponseParsingTests
{
    private const string RealBatStatus = """
        {
            "id": 2319,
            "src": "VenusE 3.0-ccc837b32990",
            "result": {
                "id": 0,
                "soc": 100,
                "charg_flag": true,
                "dischrg_flag": true,
                "bat_temp": 24.0,
                "bat_capacity": 5120.0,
                "rated_capacity": 5120.0
            }
        }
        """;

    private const string RealEsStatus = """
        {
            "id": 2321,
            "src": "VenusE 3.0-ccc837b32990",
            "result": {
                "id": 0, "bat_soc": 100, "bat_cap": 5120, "pv_power": 0, "ongrid_power": 0,
                "offgrid_power": 0, "total_pv_energy": 0, "total_grid_output_energy": 0,
                "total_grid_input_energy": 17222, "total_load_energy": 0
            }
        }
        """;

    [Fact]
    public void Parses_real_battery_status()
    {
        var status = MarstekResponse.Parse<BatteryStatus>(RealBatStatus);

        Assert.Equal(100, status.Soc);
        Assert.Equal(5120, status.RemainingWh);
        Assert.Equal(5120, status.RatedWh);
        Assert.Equal(24, status.TemperatureC);
        Assert.True(status.ChargeAllowed);
    }

    [Fact]
    public void Real_es_status_has_no_battery_power_on_fw_150()
    {
        var status = MarstekResponse.Parse<EsStatus>(RealEsStatus);

        Assert.Equal(100, status.Soc);
        Assert.Null(status.BatteryPowerW);
    }

    [Fact]
    public void Real_es_status_during_outage_reports_backup_load()
    {
        // Recorded on 2026-11-17: grid is down, the battery powers the backup socket.
        const string raw = """
            {"id":6981,"src":"VenusE 3.0-ccc837b32990","result":{"id":0,"bat_soc":99,"bat_cap":5120,
            "pv_power":0,"ongrid_power":0,"offgrid_power":173,"total_pv_energy":0,
            "total_grid_output_energy":0,"total_grid_input_energy":17577,"total_load_energy":0}}
            """;

        var status = MarstekResponse.Parse<EsStatus>(raw);

        Assert.Equal(173, status.OffGridPowerW);
        Assert.Equal(0, status.OnGridPowerW);
        Assert.Equal(0, status.PvPowerW);
    }

    [Fact]
    public void Accepts_soc_as_string_and_flags_as_numbers()
    {
        const string raw = """{"id":1,"result":{"soc":"42","charg_flag":1,"dischrg_flag":"false"}}""";

        var status = MarstekResponse.Parse<BatteryStatus>(raw);

        Assert.Equal(42, status.Soc);
        Assert.True(status.ChargeAllowed);
        Assert.False(status.DischargeAllowed);
    }

    [Fact]
    public void Error_response_throws_with_code()
    {
        const string raw = """{"id":0,"src":"x","error":{"code":-32601,"message":"Method not found"}}""";

        var ex = Assert.Throws<MarstekApiException>(() => MarstekResponse.Parse<BatteryStatus>(raw));
        Assert.Equal(-32601, ex.Code);
    }
}

using System.Net;
using System.Text.Json.Serialization;

namespace Marstek.Core;

/// <summary>Marstek.GetDevice response.</summary>
public sealed record DeviceInfo
{
    [JsonPropertyName("device")] public string? Model { get; init; }
    [JsonPropertyName("ver")] public int? Firmware { get; init; }
    [JsonPropertyName("ble_mac")] public string? BleMac { get; init; }
    [JsonPropertyName("wifi_mac")] public string? WifiMac { get; init; }
    [JsonPropertyName("wifi_name")] public string? WifiName { get; init; }
    [JsonPropertyName("ip")] public string? Ip { get; init; }
}

/// <summary>Bat.GetStatus response.</summary>
public sealed record BatteryStatus
{
    /// <summary>State of charge, %.</summary>
    [JsonPropertyName("soc")] public double? Soc { get; init; }

    /// <summary>Whether charging is allowed.</summary>
    [JsonPropertyName("charg_flag")] public bool? ChargeAllowed { get; init; }

    /// <summary>Whether discharging is allowed.</summary>
    [JsonPropertyName("dischrg_flag")] public bool? DischargeAllowed { get; init; }

    /// <summary>Battery temperature, °C.</summary>
    [JsonPropertyName("bat_temp")] public double? TemperatureC { get; init; }

    /// <summary>Remaining energy, Wh.</summary>
    [JsonPropertyName("bat_capacity")] public double? RemainingWh { get; init; }

    /// <summary>Rated capacity, Wh.</summary>
    [JsonPropertyName("rated_capacity")] public double? RatedWh { get; init; }
}

/// <summary>ES.GetStatus response. Any field may be missing depending on the firmware.</summary>
public sealed record EsStatus
{
    [JsonPropertyName("bat_soc")] public double? Soc { get; init; }
    [JsonPropertyName("bat_cap")] public double? CapacityWh { get; init; }
    [JsonPropertyName("pv_power")] public double? PvPowerW { get; init; }
    [JsonPropertyName("ongrid_power")] public double? OnGridPowerW { get; init; }
    [JsonPropertyName("offgrid_power")] public double? OffGridPowerW { get; init; }

    /// <summary>Battery power, W. Not reported by Venus E V3 firmware 150.</summary>
    [JsonPropertyName("bat_power")] public double? BatteryPowerW { get; init; }

    [JsonPropertyName("total_pv_energy")] public double? TotalPvEnergy { get; init; }
    [JsonPropertyName("total_grid_output_energy")] public double? TotalGridOutputWh { get; init; }
    [JsonPropertyName("total_grid_input_energy")] public double? TotalGridInputWh { get; init; }
    [JsonPropertyName("total_load_energy")] public double? TotalLoadWh { get; init; }
}

/// <summary>A device that answered the broadcast.</summary>
public sealed record DiscoveredDevice(IPAddress Address, DeviceInfo? Info, string Raw);

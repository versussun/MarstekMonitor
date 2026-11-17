namespace Marstek.Core.Monitoring;

public enum ConnectionStatus
{
    /// <summary>No battery IP configured.</summary>
    NotConfigured,

    /// <summary>Waiting for the first response.</summary>
    Connecting,

    /// <summary>The last poll succeeded.</summary>
    Online,

    /// <summary>The last poll failed, but the data is still recent.</summary>
    Stale,

    /// <summary>The battery has not responded for a while.</summary>
    Offline,
}

public enum ChargeTrend
{
    Unknown,
    Idle,
    Charging,
    Discharging,
}

/// <summary>Snapshot of the battery state for the UI and notifications.</summary>
public sealed record MonitorState(
    ConnectionStatus Connection,
    double? Soc,
    double? RemainingWh,
    double? RatedWh,
    double? TemperatureC,
    ChargeTrend Trend,
    DateTime? LastUpdated,
    string? LastError)
{
    public static MonitorState NotConfigured { get; } =
        new(ConnectionStatus.NotConfigured, null, null, null, null, ChargeTrend.Unknown, null, null);

    public static MonitorState Connecting { get; } =
        new(ConnectionStatus.Connecting, null, null, null, null, ChargeTrend.Unknown, null, null);

    /// <summary>Whether there is any charge data at all.</summary>
    public bool HasData => Soc is not null;

    // Power flows from ES.GetStatus. null — the firmware did not respond or did not send the field.

    /// <summary>Load on the backup (off-grid) socket, W.</summary>
    public double? OffGridPowerW { get; init; }

    /// <summary>Exchange with the grid through the grid port, W: positive — drawing from the grid, negative — feeding into it.</summary>
    public double? GridPowerW { get; init; }

    /// <summary>Solar panel power, W (Venus E has no panel input, so it is always 0).</summary>
    public double? PvPowerW { get; init; }

    public bool HasPowerData => OffGridPowerW is not null || GridPowerW is not null || PvPowerW is not null;

    /// <summary>Current consumption: backup socket load plus power fed into the house grid, W.</summary>
    public double? ConsumptionW =>
        HasPowerData ? Math.Max(0, OffGridPowerW ?? 0) + Math.Max(0, -(GridPowerW ?? 0)) : null;

    /// <summary>
    /// Net power into the battery, W: positive — charging, negative — discharging.
    /// Grid import plus solar minus the backup socket load (which passes through the battery's inverter).
    /// </summary>
    public double? BatteryPowerW =>
        HasPowerData ? (GridPowerW ?? 0) + (PvPowerW ?? 0) - (OffGridPowerW ?? 0) : null;

    /// <summary>How much power goes into the battery for charging, W.</summary>
    public double? ChargeInputW => BatteryPowerW is { } power ? Math.Max(0, power) : null;

    /// <summary>Time until the discharge limit or until full; null — idle or unknown.</summary>
    public RuntimeEstimate? Estimate { get; init; }
}

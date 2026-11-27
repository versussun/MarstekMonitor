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

    /// <summary>
    /// true — <see cref="RemainingWh"/> was just read with Bat.GetStatus; false — carried over from an
    /// earlier reading and moved by the change of the charge percentage (Bat.GetStatus is not sent every poll).
    /// Only a fresh value may be compared to tell an outage from the grid.
    /// </summary>
    public bool RemainingWhFresh { get; init; } = true;

    /// <summary>Requests of the last poll: how long each reply took, retries, requests left unanswered.</summary>
    public IReadOnlyList<CallReport> LastCalls { get; init; } = [];

    /// <summary>How long the slowest request of the last poll took, retries and timeouts included; null — no requests.</summary>
    public TimeSpan? SlowestCall => LastCalls.Count > 0 ? LastCalls.Max(c => c.TotalTime) : null;

    // Power flows from ES.GetStatus, from the battery's point of view. null — the firmware did not respond
    // or did not send the field. Observed on a Venus E 3.0 (FW 150):
    //   outage:                   ongrid 0,     offgrid = load — the battery feeds the backup socket;
    //   grid present, full:       ongrid 0,     offgrid = load — the socket runs straight from the grid;
    //   grid present, charging:   ongrid −1483, offgrid = load — the load is not part of ongrid.

    /// <summary>Load on the backup (off-grid) socket, W. With the grid present it is powered by the grid, not the battery.</summary>
    public double? OffGridPowerW { get; init; }

    /// <summary>Power through the grid port, W: negative — the battery charges from the grid, positive — it feeds the house.</summary>
    public double? GridPowerW { get; init; }

    /// <summary>Solar panel power, W (Venus E has no panel input, so it is always 0).</summary>
    public double? PvPowerW { get; init; }

    public bool HasPowerData => OffGridPowerW is not null || GridPowerW is not null || PvPowerW is not null;

    /// <summary>Current consumption: backup socket load plus power the battery feeds into the house, W.</summary>
    public double? ConsumptionW =>
        HasPowerData ? Math.Max(0, OffGridPowerW ?? 0) + Math.Max(0, GridPowerW ?? 0) : null;

    /// <summary>Whether the station runs on grid power; null — can't tell (see RuntimeEstimator).</summary>
    public bool? GridPresent { get; init; }

    /// <summary>Net battery power, W: positive — charging, negative — discharging; null — unknown.</summary>
    public double? BatteryPowerW { get; init; }

    /// <summary>
    /// Everything that comes into the station, W: grid power for charging, solar, and — with the grid
    /// present — the backup socket load that the grid powers directly. Null while it is unclear whether
    /// the backup socket runs from the grid or from the battery. Input − output = battery charging power.
    /// </summary>
    public double? InputW
    {
        get
        {
            if (!HasPowerData) return null;
            var gridIn = Math.Max(0, -(GridPowerW ?? 0));
            var solar = Math.Max(0, PvPowerW ?? 0);
            var backupLoad = Math.Max(0, OffGridPowerW ?? 0);
            return GridPresent switch
            {
                true => gridIn + solar + backupLoad,
                false => gridIn + solar,
                null when backupLoad > 0 && gridIn == 0 && solar == 0 => null,
                null => gridIn + solar,
            };
        }
    }

    /// <summary>Charging power: what the battery takes from the grid plus solar, W.</summary>
    public double? ChargeInputW =>
        HasPowerData ? Math.Max(0, -(GridPowerW ?? 0)) + Math.Max(0, PvPowerW ?? 0) : null;

    /// <summary>Time until the discharge limit or until full; null — idle or unknown.</summary>
    public RuntimeEstimate? Estimate { get; init; }
}

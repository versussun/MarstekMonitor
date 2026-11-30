namespace Marstek.Tray.Localization;

/// <summary>
/// All interface texts in one language. Every property is required,
/// so a language that misses a string does not compile.
/// </summary>
internal sealed class Strings
{
    // Units
    public required string Watt { get; init; }
    public required string WattHour { get; init; }

    // Battery state
    public required string Charging { get; init; }
    public required string Discharging { get; init; }
    public required string Idle { get; init; }

    /// <summary>(remaining, rated, unit) → "4454 of 5120 Wh".</summary>
    public required Func<string, string, string, string> EnergyOf { get; init; }

    /// <summary>Display label for everything coming into the station (grid, solar).</summary>
    public required string Input { get; init; }

    /// <summary>Display label for the consumption (what the battery powers).</summary>
    public required string Output { get; init; }

    // Output chart
    /// <summary>Chart title: "Output · reply time · last hour", each series in its own color.</summary>
    public required string ReplyTime { get; init; }
    public required string LastHour { get; init; }
    public required Func<int, string> MinutesAgo { get; init; }
    public required string Now { get; init; }
    public required string CollectingData { get; init; }

    /// <summary>Shown instead of "idle" when the station runs on grid power.</summary>
    public required string OnGridPower { get; init; }

    /// <summary>(input, output) → the power line of the tray tooltip.</summary>
    public required Func<string, string, string> TooltipPowers { get; init; }

    // Time estimate; the argument is a duration formatted with the strings below
    public required Func<string, string> TimeLeft { get; init; }
    public required Func<string, string> TimeToFull { get; init; }
    public required Func<string, string> TooltipTimeLeft { get; init; }
    public required Func<string, string> TooltipTimeToFull { get; init; }
    public required string DischargeLimitReached { get; init; }
    public required Func<int, string> Minutes { get; init; }
    public required Func<int, int, string> HoursMinutes { get; init; }
    public required Func<int, string> Hours { get; init; }
    public required Func<int, int, string> DaysHours { get; init; }

    // Connection
    public required string NotConfigured { get; init; }
    public required string Connecting { get; init; }
    public required string Online { get; init; }
    public required Func<DateTime, string> UpdatedAt { get; init; }
    public required string NoResponse { get; init; }
    public required Func<DateTime, string> NoResponseDataFrom { get; init; }
    public required string Offline { get; init; }
    public required Func<DateTime, string> OfflineSince { get; init; }

    // Requests of the last poll: "ES.GetStatus 0.31 s · Bat.GetStatus: no reply"
    public required string Seconds { get; init; }
    public required string NoReply { get; init; }

    /// <summary>How many times a request was sent (2 or more).</summary>
    public required Func<int, string> Attempts { get; init; }

    /// <summary>Tooltip of the request line: what is asked and how often.</summary>
    public required string RequestsHint { get; init; }

    // Settings
    public required string Settings { get; init; }
    public required string BatteryIp { get; init; }
    public required string Find { get; init; }
    public required string Port { get; init; }
    public required string PollInterval { get; init; }
    public required string WarnAt { get; init; }
    public required string CriticalLevel { get; init; }
    public required string DischargeDepth { get; init; }
    public required string DischargeDepthHint { get; init; }
    public required string Language { get; init; }
    public required string SystemLanguage { get; init; }
    public required string StartWithWindows { get; init; }
    public required string CheckForUpdatesAutomatically { get; init; }
    public required string Save { get; init; }

    // Messages in the window
    public required string Saved { get; init; }
    public required Func<string, string> CouldNotSave { get; init; }
    public required Func<string, string> CouldNotChangeAutostart { get; init; }
    public required string Searching { get; init; }
    public required string BatteryNotFound { get; init; }
    public required Func<string, string> FoundOne { get; init; }
    public required Func<string, string> FoundSeveral { get; init; }
    public required Func<string, string> SearchFailed { get; init; }
    public required string InvalidIp { get; init; }
    public required string InvalidPort { get; init; }
    public required Func<int, int, string> InvalidInterval { get; init; }
    public required string InvalidThresholds { get; init; }
    public required string CriticalNotBelowLow { get; init; }
    public required Func<int, int, string> InvalidDischargeDepth { get; init; }
    public required Func<string, string> StartupFailed { get; init; }

    // Updates
    /// <summary>Button in the window and item of the tray menu.</summary>
    public required string CheckForUpdates { get; init; }
    public required Func<string, string> AppVersion { get; init; }
    public required string CheckingForUpdates { get; init; }
    public required Func<string, string> UpToDate { get; init; }
    public required Func<string, string> UpdateCheckFailed { get; init; }

    /// <summary>Link in the window and item of the tray menu: "Download version 1.10.0".</summary>
    public required Func<string, string> DownloadUpdate { get; init; }
    public required Func<string, string> UpdateAvailableTitle { get; init; }

    /// <summary>The argument is the running version.</summary>
    public required Func<string, string> UpdateAvailableMessage { get; init; }

    // Tray menu
    public required string Open { get; init; }
    public required string RefreshNow { get; init; }
    public required string Exit { get; init; }

    // Notifications
    public required Func<double, string> LowChargeTitle { get; init; }
    public required Func<int, string> LowChargeMessage { get; init; }
    public required Func<double, string> CriticalChargeTitle { get; init; }
    public required Func<int, string> CriticalChargeMessage { get; init; }
    public required string ConnectionLostTitle { get; init; }
    public required Func<DateTime?, string> ConnectionLostMessage { get; init; }
}

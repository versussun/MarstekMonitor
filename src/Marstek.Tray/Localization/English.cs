namespace Marstek.Tray.Localization;

internal static class English
{
    public static Strings Strings { get; } = new()
    {
        Watt = "W",
        WattHour = "Wh",

        Charging = "charging",
        Discharging = "discharging",
        Idle = "idle",
        EnergyOf = (remaining, rated, unit) => $"{remaining} of {rated} {unit}",
        Input = "Input",
        Output = "Output",
        OnGridPower = "on grid power",
        ReplyTime = "Reply time",
        LastHour = "last hour",
        MinutesAgo = m => $"−{m} min",
        Now = "now",
        CollectingData = "Collecting data…",
        TooltipPowers = (input, output) => $"Input {input} · output {output}",

        TimeLeft = duration => $"≈ {duration} left",
        TimeToFull = duration => $"Full in ≈ {duration}",
        TooltipTimeLeft = duration => $"≈ {duration} left",
        TooltipTimeToFull = duration => $"full in ≈ {duration}",
        DischargeLimitReached = "Discharge limit reached",
        Minutes = m => $"{m} min",
        HoursMinutes = (h, m) => $"{h} h {m} min",
        Hours = h => $"{h} h",
        DaysHours = (d, h) => h == 0 ? $"{d} d" : $"{d} d {h} h",

        NotConfigured = "No battery selected",
        Connecting = "Connecting…",
        Online = "Online",
        UpdatedAt = t => $"Updated at {t:HH:mm:ss}",
        NoResponse = "No response",
        NoResponseDataFrom = t => $"No response, data from {t:HH:mm}",
        Offline = "No connection to the battery",
        OfflineSince = t => $"Offline since {t:HH:mm}",

        Seconds = "s",
        NoReply = "no reply",
        Attempts = n => $"{n} attempts",
        RequestsHint = "Requests of the last poll and how long the battery took to reply.\n" +
                       "ES.GetStatus (charge, power) is sent every poll. Bat.GetStatus (exact Wh, temperature) " +
                       "is sent only while the backup socket alone draws power, every 5 min — that is how an outage " +
                       "is noticed. It is the request linked to the battery freezing, so it is not sent otherwise.\n" +
                       "The refresh button asks for both only in that case.",

        Settings = "Settings",
        BatteryIp = "Battery IP",
        Find = "Find",
        Port = "Port",
        PollInterval = "Poll interval, s",
        WarnAt = "Warn at, %",
        CriticalLevel = "Critical level, %",
        DischargeDepth = "Discharge depth (DOD), %",
        DischargeDepthHint = "The same value as in the Marstek app (88 % by default). The battery stops discharging " +
                             "at 100 − DOD %, so the time left is counted down to that level.",
        Language = "Language",
        SystemLanguage = "System default",
        StartWithWindows = "Start with Windows",
        CheckForUpdatesAutomatically = "Check for updates automatically",
        Save = "Save",

        Saved = "Saved",
        CouldNotSave = error => $"Could not save: {error}",
        CouldNotChangeAutostart = error => $"Could not change autostart: {error}",
        Searching = "Searching for the battery on the network…",
        BatteryNotFound = "Battery not found. Enter its IP manually — you can find it in your router or the Marstek app.",
        FoundOne = name => $"Found {name}.",
        FoundSeveral = names => $"Found several: {names}. The first one is selected.",
        SearchFailed = error => $"Search failed: {error}",
        InvalidIp = "Enter the battery IP, e.g. 192.168.1.63",
        InvalidPort = "Port must be a number from 1 to 65535",
        InvalidInterval = (min, max) => $"Poll interval must be {min}–{max} seconds (the battery can't keep up with faster polling)",
        InvalidThresholds = "Thresholds must be 0–95 % (0 — disabled)",
        CriticalNotBelowLow = "The critical level must be below the warning threshold",
        InvalidDischargeDepth = (min, max) => $"Discharge depth must be {min}–{max} %, the same as set on the battery",
        StartupFailed = error => $"Marstek Monitor failed to start:\n{error}",

        CheckForUpdates = "Check for updates",
        AppVersion = version => $"Version {version}",
        CheckingForUpdates = "Checking for updates…",
        UpToDate = version => $"You have the latest version ({version}).",
        UpdateCheckFailed = error => $"Could not check for updates: {error}",
        DownloadUpdate = version => $"Download version {version}",
        UpdateAvailableTitle = version => $"Marstek Monitor {version} is available",
        UpdateAvailableMessage = current => $"You have {current}. Click to open the download page.",

        Open = "Open",
        RefreshNow = "Refresh now",
        Exit = "Exit",

        LowChargeTitle = soc => $"Low battery: {soc:0} %",
        LowChargeMessage = threshold => $"Charge has dropped to the {threshold} % threshold.",
        CriticalChargeTitle = soc => $"Battery almost empty: {soc:0} %",
        CriticalChargeMessage = threshold => $"Charge has dropped to the critical level ({threshold} %).",
        ConnectionLostTitle = "Battery connection lost",
        ConnectionLostMessage = lastSeen =>
            $"Marstek has not responded{(lastSeen is { } t ? $" since {t:HH:mm}" : "")}. Check the battery's Wi-Fi and your network.",
    };
}

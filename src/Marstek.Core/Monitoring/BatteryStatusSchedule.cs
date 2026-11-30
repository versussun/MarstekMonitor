namespace Marstek.Core.Monitoring;

/// <summary>
/// When to send Bat.GetStatus. Other Local API users link it to the battery freezing and rebooting,
/// and ES.GetStatus already carries the charge and the power flows, so it is sent for one purpose only:
/// while only the backup socket draws power, the exact remaining Wh is what tells an outage from the grid
/// powering the socket (see <see cref="RuntimeEstimator"/>). At any other time it is not sent at all —
/// not at start, not on "Refresh now", not when ES.GetStatus fails — so there is no temperature then.
/// </summary>
public static class BatteryStatusSchedule
{
    /// <summary>While only the backup socket draws power: often enough to notice an outage within minutes.</summary>
    public static TimeSpan OutageWatch { get; } = TimeSpan.FromMinutes(5);

    /// <summary>Shortest gap before a reading that starts outage watching (the first reference Wh).</summary>
    public static TimeSpan ReferenceGap { get; } = TimeSpan.FromMinutes(2);

    /// <param name="now">Time of this poll.</param>
    /// <param name="lastAttempt">When Bat.GetStatus was last sent (answered or not); null — never.</param>
    /// <param name="manual">"Refresh now": during outage watching, the exact Wh is read at once.</param>
    /// <param name="onlyBackupSocketDraws">Outage or grid bypass can't be told apart without the exact Wh.</param>
    /// <param name="hasReference">The estimator already has a reference Wh to compare with.</param>
    public static bool IsDue(DateTime now, DateTime? lastAttempt, bool manual, bool onlyBackupSocketDraws, bool hasReference)
    {
        if (!onlyBackupSocketDraws) return false;
        if (manual || lastAttempt is not { } last) return true;

        var since = now - last;
        return since >= OutageWatch || (!hasReference && since >= ReferenceGap);
    }
}

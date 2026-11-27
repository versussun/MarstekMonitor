namespace Marstek.Core.Monitoring;

/// <summary>
/// When to send Bat.GetStatus. Other Local API users link it to the battery freezing and rebooting,
/// and ES.GetStatus already carries the charge and the power flows, so it is sent only when it adds
/// something: the exact remaining Wh is what tells an outage from the grid powering the backup socket
/// (see <see cref="RuntimeEstimator"/>); otherwise it is only needed for the temperature.
/// </summary>
public static class BatteryStatusSchedule
{
    /// <summary>While only the backup socket draws power: often enough to notice an outage within minutes.</summary>
    public static TimeSpan OutageWatch { get; } = TimeSpan.FromMinutes(5);

    /// <summary>Otherwise: charging, feeding the house, nothing drawn — the temperature and the exact Wh.</summary>
    public static TimeSpan Routine { get; } = TimeSpan.FromMinutes(30);

    /// <summary>Shortest gap before a reading that starts outage watching (the first reference Wh).</summary>
    public static TimeSpan ReferenceGap { get; } = TimeSpan.FromMinutes(2);

    /// <param name="now">Time of this poll.</param>
    /// <param name="lastAttempt">When Bat.GetStatus was last sent (answered or not); null — never.</param>
    /// <param name="manual">"Refresh now": everything is requested.</param>
    /// <param name="esAnswered">ES.GetStatus answered with the charge; otherwise Bat.GetStatus is the only source.</param>
    /// <param name="onlyBackupSocketDraws">Outage or grid bypass can't be told apart without the exact Wh.</param>
    /// <param name="hasReference">The estimator already has a reference Wh to compare with.</param>
    public static bool IsDue(DateTime now, DateTime? lastAttempt, bool manual, bool esAnswered,
        bool onlyBackupSocketDraws, bool hasReference)
    {
        if (manual || !esAnswered || lastAttempt is not { } last) return true;

        var since = now - last;
        if (onlyBackupSocketDraws)
            return since >= OutageWatch || (!hasReference && since >= ReferenceGap);

        return since >= Routine;
    }
}

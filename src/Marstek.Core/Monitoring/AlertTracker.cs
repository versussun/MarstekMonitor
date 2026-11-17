namespace Marstek.Core.Monitoring;

public enum AlertKind
{
    LowCharge,
    CriticalCharge,
    ConnectionLost,
}

/// <summary>A notification to show. The wording is up to the UI, so it can be localized.</summary>
/// <param name="Soc">Charge when the alert fired, % (charge alerts).</param>
/// <param name="ThresholdPercent">The threshold that was crossed, % (charge alerts).</param>
/// <param name="LastSeen">When the battery last responded (connection alert).</param>
public sealed record Alert(AlertKind Kind, double? Soc = null, int? ThresholdPercent = null, DateTime? LastSeen = null);

/// <summary>
/// Decides when to show a notification. Each warning fires once and is re-armed only after
/// the charge rises above the threshold plus hysteresis, so that hovering around 19↔20 %
/// does not turn into a stream of notifications.
/// </summary>
public sealed class AlertTracker
{
    private bool _lowArmed = true;
    private bool _criticalArmed = true;
    private bool _offlineArmed = true;
    private DateTime? _notOnlineSince;

    /// <summary>Low-charge threshold, %. 0 — disabled.</summary>
    public int LowPercent { get; set; } = 20;

    /// <summary>Critical threshold, %. 0 — disabled.</summary>
    public int CriticalPercent { get; set; } = 10;

    /// <summary>How many percent above the threshold the charge must rise before the warning can fire again.</summary>
    public int HysteresisPercent { get; set; } = 5;

    /// <summary>How long without a connection before reporting it as lost.</summary>
    public TimeSpan ConnectionLostAfter { get; set; } = TimeSpan.FromMinutes(5);

    public Alert? Evaluate(MonitorState state, DateTime now)
    {
        if (state.Connection is ConnectionStatus.NotConfigured)
            return null;

        if (state.Connection is ConnectionStatus.Online)
        {
            _notOnlineSince = null;
            _offlineArmed = true;
            return state.Soc is { } soc ? EvaluateCharge(soc) : null;
        }

        _notOnlineSince ??= now;
        if (_offlineArmed && now - _notOnlineSince >= ConnectionLostAfter)
        {
            _offlineArmed = false;
            return new Alert(AlertKind.ConnectionLost, LastSeen: state.LastUpdated);
        }

        return null;
    }

    private Alert? EvaluateCharge(double soc)
    {
        if (CriticalPercent > 0 && soc >= CriticalPercent + HysteresisPercent) _criticalArmed = true;
        if (LowPercent > 0 && soc >= LowPercent + HysteresisPercent) _lowArmed = true;

        if (CriticalPercent > 0 && soc <= CriticalPercent && _criticalArmed)
        {
            _criticalArmed = false;
            _lowArmed = false; // no need for the milder warning after the critical one
            return new Alert(AlertKind.CriticalCharge, soc, CriticalPercent);
        }

        if (LowPercent > 0 && soc <= LowPercent && _lowArmed)
        {
            _lowArmed = false;
            return new Alert(AlertKind.LowCharge, soc, LowPercent);
        }

        return null;
    }
}

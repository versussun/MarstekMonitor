namespace Marstek.Core.Monitoring;

public enum AlertKind
{
    LowCharge,
    CriticalCharge,
    ConnectionLost,
}

public sealed record Alert(AlertKind Kind, string Title, string Message);

/// <summary>
/// Решает, когда показывать уведомление. Каждое предупреждение срабатывает один раз
/// и «перевзводится» только после того, как заряд поднимется выше порога + гистерезис,
/// чтобы колебания 19↔20 % не превращались в поток уведомлений.
/// </summary>
public sealed class AlertTracker
{
    private bool _lowArmed = true;
    private bool _criticalArmed = true;
    private bool _offlineArmed = true;
    private DateTime? _notOnlineSince;

    /// <summary>Порог предупреждения, %. 0 — выключено.</summary>
    public int LowPercent { get; set; } = 20;

    /// <summary>Критический порог, %. 0 — выключено.</summary>
    public int CriticalPercent { get; set; } = 10;

    /// <summary>На сколько процентов заряд должен подняться выше порога, чтобы предупреждение сработало снова.</summary>
    public int HysteresisPercent { get; set; } = 5;

    /// <summary>Через сколько без связи сообщить о её потере.</summary>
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
            var since = state.LastUpdated is { } last ? $" с {last:HH:mm}" : "";
            return new Alert(AlertKind.ConnectionLost, "Нет связи с батареей",
                $"Marstek не отвечает{since}. Проверьте Wi-Fi батареи и сеть.");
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
            _lowArmed = false; // более мягкое предупреждение после критического не нужно
            return new Alert(AlertKind.CriticalCharge, $"Батарея почти разряжена: {soc:0} %",
                $"Заряд упал до критического уровня ({CriticalPercent} %).");
        }

        if (LowPercent > 0 && soc <= LowPercent && _lowArmed)
        {
            _lowArmed = false;
            return new Alert(AlertKind.LowCharge, $"Низкий заряд батареи: {soc:0} %",
                $"Заряд опустился до порога {LowPercent} %.");
        }

        return null;
    }
}

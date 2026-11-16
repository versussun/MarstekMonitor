namespace Marstek.Core.Monitoring;

/// <summary>
/// Определяет, заряжается батарея или разряжается, по изменению оставшихся Wh.
/// Нужен потому, что прошивка Venus E V3 (150) не отдаёт bat_power.
/// </summary>
/// <param name="minDeltaWh">Изменение, которое считаем реальным, а не шумом.</param>
/// <param name="idleAfter">Через сколько без изменений считаем, что батарея простаивает.</param>
public sealed class TrendTracker(double minDeltaWh = 5, TimeSpan? idleAfter = null)
{
    private readonly TimeSpan _idleAfter = idleAfter ?? TimeSpan.FromMinutes(10);
    private double? _referenceWh;
    private DateTime _referenceTime;

    public ChargeTrend Trend { get; private set; } = ChargeTrend.Unknown;

    public ChargeTrend Update(double? remainingWh, DateTime now)
    {
        if (remainingWh is not { } wh)
            return Trend;

        if (_referenceWh is not { } reference)
        {
            _referenceWh = wh;
            _referenceTime = now;
            return Trend;
        }

        // Точка отсчёта сдвигается только при заметном изменении,
        // поэтому медленный разряд накапливается за несколько опросов и всё равно будет замечен.
        var delta = wh - reference;
        if (Math.Abs(delta) >= minDeltaWh)
        {
            Trend = delta > 0 ? ChargeTrend.Charging : ChargeTrend.Discharging;
            _referenceWh = wh;
            _referenceTime = now;
        }
        else if (now - _referenceTime >= _idleAfter)
        {
            Trend = ChargeTrend.Idle;
        }

        return Trend;
    }

    public void Reset()
    {
        _referenceWh = null;
        Trend = ChargeTrend.Unknown;
    }
}

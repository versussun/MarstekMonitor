namespace Marstek.Core.Monitoring;

public enum ConnectionStatus
{
    /// <summary>IP батареи не задан.</summary>
    NotConfigured,

    /// <summary>Ждём первый ответ.</summary>
    Connecting,

    /// <summary>Последний опрос успешен.</summary>
    Online,

    /// <summary>Последний опрос не удался, но данные ещё свежие.</summary>
    Stale,

    /// <summary>Батарея давно не отвечает.</summary>
    Offline,
}

public enum ChargeTrend
{
    Unknown,
    Idle,
    Charging,
    Discharging,
}

/// <summary>Снимок состояния батареи для UI и уведомлений.</summary>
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

    /// <summary>Есть ли хоть какие-то данные о заряде.</summary>
    public bool HasData => Soc is not null;
}

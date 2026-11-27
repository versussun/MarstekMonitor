using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class BatteryStatusScheduleTests
{
    private static readonly DateTime T0 = new(2026, 11, 27, 12, 0, 0);

    private static bool Due(double minutesSinceLast, bool manual = false, bool esAnswered = true,
        bool onlyBackupSocket = false, bool hasReference = true) =>
        BatteryStatusSchedule.IsDue(T0.AddMinutes(minutesSinceLast), T0, manual, esAnswered, onlyBackupSocket, hasReference);

    [Fact]
    public void Asked_on_the_first_poll() =>
        Assert.True(BatteryStatusSchedule.IsDue(T0, lastAttempt: null, manual: false, esAnswered: true,
            onlyBackupSocketDraws: false, hasReference: false));

    [Fact]
    public void Asked_on_a_manual_refresh() => Assert.True(Due(0.5, manual: true));

    [Fact]
    public void Asked_when_es_did_not_answer() => Assert.True(Due(1, esAnswered: false));

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void Every_five_minutes_while_only_the_backup_socket_draws(double minutes, bool due) =>
        Assert.Equal(due, Due(minutes, onlyBackupSocket: true));

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Soon_when_outage_watching_starts_without_a_reference(double minutes, bool due) =>
        Assert.Equal(due, Due(minutes, onlyBackupSocket: true, hasReference: false));

    [Theory]
    [InlineData(5, false)]
    [InlineData(29, false)]
    [InlineData(30, true)]
    public void Every_half_hour_otherwise(double minutes, bool due) =>
        Assert.Equal(due, Due(minutes));
}

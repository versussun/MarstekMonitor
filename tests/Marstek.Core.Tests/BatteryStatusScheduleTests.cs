using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class BatteryStatusScheduleTests
{
    private static readonly DateTime T0 = new(2026, 11, 27, 12, 0, 0);

    private static bool Due(double minutesSinceLast, bool manual = false, bool onlyBackupSocket = true, bool hasReference = true) =>
        BatteryStatusSchedule.IsDue(T0.AddMinutes(minutesSinceLast), T0, manual, onlyBackupSocket, hasReference);

    [Fact]
    public void Asked_on_the_first_poll_of_outage_watching() =>
        Assert.True(BatteryStatusSchedule.IsDue(T0, lastAttempt: null, manual: false,
            onlyBackupSocketDraws: true, hasReference: false));

    [Fact]
    public void Asked_on_a_manual_refresh_during_outage_watching() => Assert.True(Due(0.5, manual: true));

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void Every_five_minutes_while_only_the_backup_socket_draws(double minutes, bool due) =>
        Assert.Equal(due, Due(minutes));

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Soon_when_outage_watching_starts_without_a_reference(double minutes, bool due) =>
        Assert.Equal(due, Due(minutes, hasReference: false));

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(600)]
    public void Never_otherwise(double minutes) => Assert.False(Due(minutes, onlyBackupSocket: false));

    [Fact]
    public void Not_at_start_nor_on_refresh_otherwise()
    {
        Assert.False(BatteryStatusSchedule.IsDue(T0, lastAttempt: null, manual: false,
            onlyBackupSocketDraws: false, hasReference: false));
        Assert.False(Due(0.5, manual: true, onlyBackupSocket: false));
    }
}

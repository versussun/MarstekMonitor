using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class PollBackoffTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Fact]
    public void Regular_interval_while_the_battery_answers() =>
        Assert.Equal(Minute, BatteryMonitor.NextPollDelay(Minute, 0));

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    [InlineData(4, 10)]
    [InlineData(50, 10)]
    public void Pause_doubles_after_each_failure_up_to_ten_minutes(int failures, int expectedMinutes) =>
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), BatteryMonitor.NextPollDelay(Minute, failures));

    [Fact]
    public void An_interval_longer_than_the_cap_is_never_shortened() =>
        Assert.Equal(TimeSpan.FromMinutes(30), BatteryMonitor.NextPollDelay(TimeSpan.FromMinutes(30), 3));
}

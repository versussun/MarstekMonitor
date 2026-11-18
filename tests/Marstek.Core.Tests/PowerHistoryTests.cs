using Marstek.Core.Monitoring;

namespace Marstek.Core.Tests;

public class PowerHistoryTests
{
    private static readonly DateTime T0 = new(2026, 11, 18, 15, 0, 0);

    [Fact]
    public void Keeps_only_the_last_hour()
    {
        var history = new PowerHistory();
        for (var minute = 0; minute <= 90; minute += 10)
            history.Add(T0.AddMinutes(minute), minute);

        Assert.Equal(T0.AddMinutes(30), history.Samples[0].Time);
        Assert.Equal(T0.AddMinutes(90), history.Samples[^1].Time);
        Assert.Equal(7, history.Samples.Count);
    }

    [Fact]
    public void The_same_poll_seen_twice_is_added_once()
    {
        var history = new PowerHistory();
        history.Add(T0, 173);
        history.Add(T0, 173);
        history.Add(T0.AddSeconds(-30), 150);

        Assert.Single(history.Samples);
    }

    [Fact]
    public void Saved_history_comes_back_without_readings_older_than_the_window()
    {
        var path = Path.Combine(Path.GetTempPath(), $"marstek-history-{Guid.NewGuid():N}.json");
        try
        {
            var history = new PowerHistory();
            history.Add(T0, 160);
            history.Add(T0.AddMinutes(30), 1633);
            history.Save(path);

            var restored = new PowerHistory();
            restored.Load(path, T0.AddMinutes(75));

            Assert.Equal([new PowerSample(T0.AddMinutes(30), 1633)], restored.Samples);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_damaged_file_gives_an_empty_history()
    {
        var path = Path.Combine(Path.GetTempPath(), $"marstek-history-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ not json");
            var history = new PowerHistory();
            history.Load(path, T0);

            Assert.Empty(history.Samples);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

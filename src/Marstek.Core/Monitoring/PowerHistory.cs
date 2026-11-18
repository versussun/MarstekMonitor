using System.Text.Json;

namespace Marstek.Core.Monitoring;

public sealed record PowerSample(DateTime Time, double Watts);

/// <summary>Power readings over a sliding time window (the last hour by default), oldest first.</summary>
public sealed class PowerHistory(TimeSpan? window = null)
{
    private readonly List<PowerSample> _samples = [];

    public TimeSpan Window { get; } = window ?? TimeSpan.FromHours(1);

    public IReadOnlyList<PowerSample> Samples => _samples;

    /// <summary>Adds a reading; one that is not newer than the last is ignored (the same poll seen twice).</summary>
    public void Add(DateTime time, double watts)
    {
        if (_samples.Count > 0 && time <= _samples[^1].Time) return;
        _samples.Add(new PowerSample(time, watts));
        Trim(time);
    }

    /// <summary>Drops readings older than the window, counting back from <paramref name="now"/>.</summary>
    public void Trim(DateTime now)
    {
        var cutoff = now - Window;
        var firstToKeep = _samples.FindIndex(s => s.Time >= cutoff);
        if (firstToKeep < 0) _samples.Clear();
        else if (firstToKeep > 0) _samples.RemoveRange(0, firstToKeep);
    }

    /// <summary>Saves the readings to a JSON file. Errors are swallowed: history is a convenience.</summary>
    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(_samples, MarstekJson.Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Loads readings saved earlier, keeping only those still inside the window.</summary>
    public void Load(string path, DateTime now)
    {
        try
        {
            if (!File.Exists(path)) return;
            var saved = JsonSerializer.Deserialize<List<PowerSample>>(File.ReadAllText(path), MarstekJson.Options);
            if (saved is null) return;

            _samples.Clear();
            foreach (var sample in saved.Where(s => s.Time <= now).OrderBy(s => s.Time))
                Add(sample.Time, sample.Watts);
            Trim(now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _samples.Clear();
        }
    }
}

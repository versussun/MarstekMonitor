using System.IO;
using System.Net;
using System.Text.Json;
using Marstek.Core.Monitoring;

namespace Marstek.Tray;

/// <summary>App settings: %AppData%\MarstekMonitor\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>The battery's network module is weak: polling more often than once a minute risks freezing or rebooting it.</summary>
    public const int MinIntervalSeconds = 60;

    /// <summary>DOD range accepted by the battery (DOD.SET in the Local API).</summary>
    public const int MinDischargeDepth = 30;
    public const int MaxDischargeDepth = 88;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MarstekMonitor", "settings.json");

    public string? DeviceIp { get; set; }
    public int DevicePort { get; set; } = 30000;
    public int PollIntervalSeconds { get; set; } = 60;
    public int LowPercent { get; set; } = 20;
    public int CriticalPercent { get; set; } = 10;

    /// <summary>Discharge depth set on the battery, %: it stops discharging at 100 − DOD %. 88 is the factory default.</summary>
    public int DischargeDepthPercent { get; set; } = MaxDischargeDepth;

    /// <summary>Interface language code ("en", "uk"); null — same as Windows.</summary>
    public string? Language { get; set; }

    /// <summary>Look for a new release on GitHub at startup and once a day.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>The release last announced in a notification, so the same one is not announced every day.</summary>
    public string? NotifiedUpdateVersion { get; set; }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Corrupted file — start from the defaults.
        }

        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
    }

    public MonitorSettings? ToMonitorSettings() =>
        IPAddress.TryParse(DeviceIp, out var ip)
            ? new MonitorSettings(
                ip,
                DevicePort,
                TimeSpan.FromSeconds(Math.Max(MinIntervalSeconds, PollIntervalSeconds)),
                Math.Clamp(DischargeDepthPercent, MinDischargeDepth, MaxDischargeDepth))
            : null;
}

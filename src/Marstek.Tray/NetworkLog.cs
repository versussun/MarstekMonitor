using System.IO;

namespace Marstek.Tray;

/// <summary>
/// Connection log: %LOCALAPPDATA%\MarstekMonitor\network.log — every request to the battery, its latency
/// and retries, and pauses while the battery is silent. Long gaps help tell whether the battery
/// rebooted. When the file passes 1 MB it becomes network.old.log and a new one starts.
/// Write errors are ignored.
/// </summary>
internal static class NetworkLog
{
    private const long MaxSize = 1024 * 1024;
    private static readonly Lock Sync = new();

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarstekMonitor", "network.log");

    public static void Write(string message)
    {
        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxSize)
                    File.Move(FilePath, Path.ChangeExtension(FilePath, ".old.log"), overwrite: true);

                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch
            {
                // logging must never break polling
            }
        }
    }
}

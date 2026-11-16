using System.IO;
using System.Security.Principal;

namespace Marstek.Tray;

/// <summary>
/// Короткий журнал служебных команд (их вызывает установщик без окон):
/// %LOCALAPPDATA%\MarstekMonitor\service.log. Ошибки записи журнала игнорируются.
/// </summary>
internal static class ServiceLog
{
    private const long MaxSize = 256 * 1024;

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarstekMonitor", "service.log");

    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxSize)
                File.Delete(FilePath);

            using var identity = WindowsIdentity.GetCurrent();
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} pid={Environment.ProcessId} user={identity.Name} " +
                       $"il={IntegrityLevel(identity)} args=[{string.Join(' ', Environment.GetCommandLineArgs().Skip(1))}] {message}";
            File.AppendAllText(FilePath, line + Environment.NewLine);
        }
        catch
        {
            // журнал не должен ломать установку
        }
    }

    private static string IntegrityLevel(WindowsIdentity identity)
    {
        // S-1-16-4096 low, 8192 medium, 12288 high, 16384 system
        var label = identity.Groups?.FirstOrDefault(g => g.Value.StartsWith("S-1-16-", StringComparison.Ordinal));
        return label?.Value switch
        {
            "S-1-16-4096" => "low",
            "S-1-16-8192" => "medium",
            "S-1-16-8448" => "medium+",
            "S-1-16-12288" => "high",
            "S-1-16-16384" => "system",
            { } other => other,
            null => "?",
        };
    }
}

using Microsoft.Win32;

namespace Marstek.Tray;

/// <summary>Autostart via HKCU\...\Run — no administrator rights needed.</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MarstekMonitor";

    private static string Command => $"\"{Environment.ProcessPath}\" --minimized";

    /// <summary>Whether autostart is enabled for this exact exe (if the exe was moved, it counts as disabled).</summary>
    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(ValueName, Command);
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

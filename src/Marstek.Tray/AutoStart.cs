using Microsoft.Win32;

namespace Marstek.Tray;

/// <summary>Автозапуск через HKCU\...\Run — права администратора не нужны.</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MarstekMonitor";

    private static string Command => $"\"{Environment.ProcessPath}\" --minimized";

    /// <summary>Включён ли автозапуск именно этого exe (если exe переместили — считается выключенным).</summary>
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

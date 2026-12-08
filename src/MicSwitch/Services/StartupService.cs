using Microsoft.Win32;

namespace MicSwitch.Services;

/// <summary>
/// "Start with Windows" uses the normal per-user Run key:
/// HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run
/// No admin rights needed. You can also see and turn it off in Task Manager > Startup apps.
/// </summary>
public static class StartupService
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "MicSwitch";

    static string Command => $"\"{Environment.ProcessPath}\" --tray";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue(ValueName) is string;
            }
            catch (Exception ex)
            {
                Log.Error("Could not read startup setting", ex);
                return false;
            }
        }
    }

    public static bool Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
                key.SetValue(ValueName, Command);
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            Log.Info($"Start with Windows: {enabled}");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Could not change startup setting", ex);
            return false;
        }
    }

    /// <summary>If the exe was moved, point the startup entry to the new place.</summary>
    public static void FixPathIfMoved()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key?.GetValue(ValueName) is string current && current != Command)
                key.SetValue(ValueName, Command);
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not update startup path: {ex.Message}");
        }
    }
}

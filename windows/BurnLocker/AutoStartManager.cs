// Reads/writes the current user's Run key — the standard, no-admin-rights-
// needed way for a Windows app to (optionally) start at sign-in. Scoped to
// HKEY_CURRENT_USER, never HKEY_LOCAL_MACHINE: this only ever affects the
// signed-in user who turned it on, never other accounts on the same
// machine, and never touches anything outside this one named value.

using Microsoft.Win32;

namespace BurnLocker;

public static class AutoStartManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BurnLocker";

    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(ValueName) is not null;
    }

    public static void SetEnabled(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (enabled)
        {
            // Assembly.Location (the old fallback here) always returns "" for
            // a single-file-published app like this one's Release build —
            // AppContext.BaseDirectory is the fallback that still works then.
            string exePath = Environment.ProcessPath
                ?? System.IO.Path.Combine(AppContext.BaseDirectory, "BurnLocker.exe");
            key.SetValue(ValueName, $"\"{exePath}\"");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}

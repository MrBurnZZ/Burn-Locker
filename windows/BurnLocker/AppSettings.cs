// Small, plain preferences file — deliberately NOT part of the vault.
// Same reasoning as the extension's `themePreference` storage key and the
// webapp's `burnLockerTheme` localStorage entry: kept under its own file
// (%LOCALAPPDATA%\BurnLocker\settings.json) so Delete vault or a duress
// wipe never resets how the app looks or whether it auto-starts.

using System.IO;
using System.Text.Json;

namespace BurnLocker;

public enum ThemePreference
{
    /// <summary>No explicit choice saved yet — follow whatever Windows itself is set to.</summary>
    System,
    Light,
    Dark,
}

public class AppSettings
{
    public ThemePreference Theme { get; set; } = ThemePreference.System;

    /// <summary>Off by default — see the roadmap: never launches at sign-in without being asked to.</summary>
    public bool LaunchAtSignIn { get; set; } = false;

    private static string FilePath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "BurnLocker", "settings.json");
    }

    public static AppSettings Load()
    {
        try
        {
            string path = FilePath();
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            // A corrupt or unreadable settings file should never take the
            // whole app down — fall back to defaults, same as a missing one.
            return new AppSettings();
        }
    }

    public void Save()
    {
        string path = FilePath();
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }
}

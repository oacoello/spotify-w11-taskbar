using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace TaskbarMediaWidget.Services;

public class AppSettings
{
    public bool OnlySpotify { get; set; } = false;
    public bool HideWhenIdle { get; set; } = false;
    public bool ProgressiveBlur { get; set; } = true;
    public bool AutoPosition { get; set; } = true;
    /// <summary>
    /// Custom Y offset from the top of the taskbar in DIPs when AutoPosition is false.
    /// </summary>
    public double CustomOffsetY { get; set; } = 360;
    /// <summary>
    /// Bottom margin above the system tray area in DIPs when AutoPosition is true.
    /// </summary>
    public double AutoBottomMargin { get; set; } = 215;
    /// <summary>
    /// Custom X offset from the left edge of the taskbar in DIPs when AutoPosition is false and the taskbar is horizontal.
    /// </summary>
    public double CustomOffsetX { get; set; } = 0;
    /// <summary>
    /// Default left margin from the left edge of the taskbar in DIPs when AutoPosition is true and the taskbar is horizontal.
    /// </summary>
    public double HorizontalLeftMargin { get; set; } = 0;
}

public static class SettingsService
{
    private const string AppName = "TaskbarMediaWidget";
    private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppName);

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // Ignore corrupted settings and return defaults
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore write errors
        }
    }

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false);
            return key?.GetValue(AppName) is string val && !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true);
            if (key is null) return;

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue(AppName, $"\"{exePath}\"");
                }
            }
            else
            {
                key.DeleteValue(AppName, false);
            }
        }
        catch
        {
            // Ignore registry errors
        }
    }
}

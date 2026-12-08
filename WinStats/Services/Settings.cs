using System.IO;
using System.Text.Json;

namespace WinStats.Services;

public sealed class Settings
{
    /// <summary>Off by default: looking up the public IP means asking an external service.</summary>
    public bool ShowPublicIp { get; set; }

    public bool MeasureLatency { get; set; } = true;

    /// <summary>"Text" shows up/down numbers in the tray icon, "Chart" a small history graph.</summary>
    public string TrayStyle { get; set; } = "Text";

    /// <summary>Shows the rates as normal-sized text on the taskbar, left of the notification area.</summary>
    public bool ShowTaskbarWidget { get; set; } = true;

    /// <summary>"System" follows the Windows app mode, otherwise "Dark" or "Light".</summary>
    public string ThemeMode { get; set; } = "System";

    /// <summary>Id of a palette in Theme.Palettes, or "accent" for the Windows accent colour.</summary>
    public string Palette { get; set; } = "standard";

    /// <summary>"Off", "Normal" (Run key) or "Elevated" (scheduled task with administrator rights); see Autostart.</summary>
    public string Autostart { get; set; } = "Off";

    /// <summary>Asks the release server once a day whether there is a newer version.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>Set when the user chose to run a downloaded exe without installing it.</summary>
    public bool SkipInstallPrompt { get; set; }

    /// <summary>Shows the Claude subscription limits; WinStats is then registered as Claude Code's status line.</summary>
    public bool ShowClaudeLimits { get; set; }

    /// <summary>The status line command Claude Code had before WinStats replaced it; restored when switched off.</summary>
    public string? ClaudePreviousStatusLine { get; set; }

    public bool ShowCpuInTaskbar { get; set; } = true;

    public bool ShowMemoryInTaskbar { get; set; } = true;

    public bool ShowGpuInTaskbar { get; set; } = true;

    /// <summary>Active time of the busiest disk.</summary>
    public bool ShowDiskInTaskbar { get; set; } = true;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinStats", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            }
        }
        catch
        {
            // A broken settings file falls back to defaults.
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Not being able to persist a toggle is not worth interrupting the user.
        }
    }
}

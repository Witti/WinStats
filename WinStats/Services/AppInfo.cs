using System.IO;
using System.Reflection;

namespace WinStats.Services;

/// <summary>Facts about this build and where it is (or would be) installed.</summary>
public static class AppInfo
{
    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    /// <summary>"1.0.7" for releases, "0.0.0-dev" for local builds.</summary>
    public static string Version { get; } =
        AppVersion.Display(Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public static bool IsDevBuild => AppVersion.IsDevBuild(Version);

    /// <summary>Address of the "latest release" API, set by the release pipeline; empty means no update checks.</summary>
    public static string UpdateFeed { get; } =
        Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateFeed")?.Value ?? "";

    public static string ExePath => Environment.ProcessPath ?? "";

    /// <summary>Per-user install location; needs no administrator rights.</summary>
    public static string InstallDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "WinStats");

    public static string InstalledExe => Path.Combine(InstallDir, "WinStats.exe");

    /// <summary>True when this process runs from the install location.</summary>
    public static bool IsInstalled =>
        ExePath.Length > 0 && string.Equals(Path.GetFullPath(ExePath), InstalledExe, StringComparison.OrdinalIgnoreCase);

    public static string SettingsDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinStats");
}

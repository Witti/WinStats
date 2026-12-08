using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace WinStats.Services;

public sealed class InstallException(string message) : Exception(message);

/// <summary>
/// WinStats installs itself: the exe copies itself into the user profile, adds a Start menu shortcut and an entry
/// under "Installed apps" in the Windows settings, and removes all of that again on uninstall.
/// Nothing here needs administrator rights.
/// </summary>
public static class Installer
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WinStats";

    private static string ShortcutPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "WinStats.lnk");

    /// <summary>
    /// Installs this exe (or replaces the installed one, for updates) and starts the installed copy.
    /// <paramref name="autostart"/>: true switches autostart on; null leaves it as it is.
    /// </summary>
    public static void Install(Settings settings, bool? autostart, Action? beforeLaunch = null)
    {
        string source = AppInfo.ExePath, target = AppInfo.InstalledExe;
        bool sameFile = string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase);

        StopInstances(target);
        if (!sameFile)
        {
            Directory.CreateDirectory(AppInfo.InstallDir);
            File.Copy(source, target, overwrite: true);
        }

        CreateShortcut(target);
        RegisterUninstall(target);

        if (autostart == true && settings.Autostart == Autostart.Off) Autostart.Apply(settings, Autostart.Normal, target);
        else Autostart.Refresh(settings, target);

        beforeLaunch?.Invoke();
        if (!sameFile) Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = AppInfo.InstallDir });
    }

    /// <summary>
    /// Removes the installed app. <paramref name="interactive"/> allows the one administrator prompt that removing
    /// an elevated autostart task needs; without it that task is left behind (it then points to a missing file).
    /// </summary>
    public static void Uninstall(Settings settings, bool removeSettings, bool interactive)
    {
        StopInstances(AppInfo.InstalledExe);

        if (settings.Autostart != Autostart.Elevated || interactive) Autostart.Apply(settings, Autostart.Off, AppInfo.InstalledExe);

        // Claude Code must not keep calling an exe that is about to be deleted.
        if (settings.ShowClaudeLimits) ClaudeMonitor.Disable(settings);

        TryDelete(ShortcutPath);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        if (removeSettings && Directory.Exists(AppInfo.SettingsDir)) Directory.Delete(AppInfo.SettingsDir, recursive: true);

        RemoveInstallDir();
    }

    /// <summary>
    /// Ends other WinStats processes running from <paramref name="exePath"/>. During an update the old version is
    /// quitting by itself, so it gets a few seconds first.
    /// </summary>
    private static void StopInstances(string exePath)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            List<Process> running = Process.GetProcessesByName("WinStats")
                .Where(p => p.Id != Environment.ProcessId
                            && string.Equals(ProcessIcons.ImagePath(p.Id), exePath, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (running.Count == 0) return;

            if (deadline.Elapsed > TimeSpan.FromSeconds(5))
            {
                foreach (Process process in running)
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(3000);
                    }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                    {
                        // Running as administrator while we are not: the user has to quit it.
                        throw new InstallException(Loc.T("Setup_CloseFirst"));
                    }
                }
                return;
            }
            Thread.Sleep(250);
        }
    }

    private static void CreateShortcut(string target)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(ShortcutPath);
        shortcut.TargetPath = target;
        shortcut.WorkingDirectory = Path.GetDirectoryName(target);
        shortcut.Description = "WinStats";
        shortcut.Save();
    }

    private static void RegisterUninstall(string target)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "WinStats");
        key.SetValue("DisplayVersion", AppInfo.Version);
        key.SetValue("Publisher", "Daniel Wittberger");
        key.SetValue("DisplayIcon", target);
        key.SetValue("InstallLocation", AppInfo.InstallDir);
        key.SetValue("UninstallString", $"\"{target}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{target}\" --uninstall --silent");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)(new FileInfo(target).Length / 1024), RegistryValueKind.DWord);
    }

    /// <summary>
    /// A running exe cannot delete itself, so a hidden command prompt removes the folder a moment after we exit.
    /// </summary>
    private static void RemoveInstallDir()
    {
        string dir = AppInfo.InstallDir;
        if (!File.Exists(Path.Combine(dir, "WinStats.exe"))) return; // only ever our own folder

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{dir}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        });
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover shortcut is harmless.
        }
    }
}

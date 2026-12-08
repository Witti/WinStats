using System.IO;
using WinStats.Services;
using WinStats.Views;

namespace WinStats;

/// <summary>Installing and uninstalling, with a dialog or silently (for updates and scripted setups).</summary>
internal static class SetupFlow
{
    /// <summary>
    /// Asks whether to install this exe. Returns true when it was installed and the installed copy was started,
    /// so this process should exit. <paramref name="beforeLaunch"/> runs right before the installed copy starts.
    /// </summary>
    public static bool OfferInstall(Settings settings, Action? beforeLaunch = null)
    {
        SetupWindow dialog = SetupWindow.ForInstall(autostart => Try(() => Installer.Install(settings, autostart ? true : null, beforeLaunch)));
        dialog.ShowDialog();
        return dialog.Done;
    }

    /// <summary>"--install": installs without questions; with <paramref name="silent"/> false it asks first. Returns the exit code.</summary>
    public static int Install(Settings settings, bool silent)
    {
        if (!silent) return OfferInstall(settings) ? 0 : 1;
        return Report(Try(() => Installer.Install(settings, autostart: null)));
    }

    /// <summary>"--uninstall": asks first unless <paramref name="silent"/>. Returns the exit code.</summary>
    public static int Uninstall(Settings settings, bool silent, bool removeSettings)
    {
        if (silent) return Report(Try(() => Installer.Uninstall(settings, removeSettings, interactive: false)));

        SetupWindow dialog = SetupWindow.ForUninstall(remove => Try(() => Installer.Uninstall(settings, remove, interactive: true)));
        dialog.ShowDialog();
        return dialog.Done ? 0 : 1;
    }

    /// <summary>Runs a setup step; returns null on success or a message for the user.</summary>
    private static string? Try(Action step)
    {
        try
        {
            step();
            return null;
        }
        catch (InstallException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Loc.F("Setup_Failed", ex.Message);
        }
    }

    /// <summary>Silent runs have nobody to tell, so failures go to the error log.</summary>
    private static int Report(string? error)
    {
        if (error is null) return 0;
        try
        {
            Directory.CreateDirectory(AppInfo.SettingsDir);
            File.AppendAllText(Path.Combine(AppInfo.SettingsDir, "error.log"), $"{DateTime.Now:O}\nSetup: {error}\n\n");
        }
        catch (IOException)
        {
            // nowhere to report it
        }
        return 2;
    }
}

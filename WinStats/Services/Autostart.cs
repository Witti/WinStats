using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace WinStats.Services;

/// <summary>
/// Starting WinStats at sign-in. "Normal" uses the per-user Run key. "Elevated" uses a scheduled task that
/// starts the app with administrator rights without a UAC prompt each time; creating or removing that task
/// needs administrator rights once.
/// </summary>
public static class Autostart
{
    public const string Off = "Off", Normal = "Normal", Elevated = "Elevated";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WinStats";
    private const string TaskName = "WinStats";

    /// <summary>
    /// Switches to <paramref name="mode"/> for the app at <paramref name="exePath"/> and saves it in the settings.
    /// Returns false when the user declined the administrator prompt or the task could not be created;
    /// nothing is changed then.
    /// </summary>
    public static bool Apply(Settings settings, string mode, string exePath)
    {
        string current = settings.Autostart;

        if (mode == Elevated)
        {
            if (!CreateTask(exePath)) return false;
        }
        else if (current == Elevated)
        {
            if (!DeleteTask()) return false;
        }

        // With the task in place the Run entry would start a second, unelevated instance first.
        SetRunValue(mode == Normal ? exePath : null);
        settings.Autostart = mode;
        settings.Save();
        return true;
    }

    /// <summary>Points the Run entry at this exe again, in case the app was moved or reinstalled.</summary>
    public static void Refresh(Settings settings, string exePath)
    {
        if (settings.Autostart == Normal) SetRunValue(exePath);
    }

    private static void SetRunValue(string? exePath)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        if (exePath is null) key.DeleteValue(ValueName, throwOnMissingValue: false);
        else key.SetValue(ValueName, AutostartTask.RunCommand(exePath));
    }

    private static bool CreateTask(string exePath)
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        if (identity.User is null) return false;

        string xml = AutostartTask.BuildXml(exePath, identity.User.Value, identity.Name);
        string file = Path.Combine(Path.GetTempPath(), $"WinStats-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            return RunSchtasks($"/create /f /tn \"{TaskName}\" /xml \"{file}\"") == 0;
        }
        finally
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    /// <summary>A missing task counts as deleted; only a declined administrator prompt is a failure.</summary>
    private static bool DeleteTask() => RunSchtasks($"/delete /f /tn \"{TaskName}\"") is not null;

    /// <summary>Runs schtasks with administrator rights (one UAC prompt unless already elevated); null if declined.</summary>
    private static int? RunSchtasks(string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("schtasks.exe", arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (process is null) return null;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception)
        {
            return null; // UAC prompt declined
        }
    }
}

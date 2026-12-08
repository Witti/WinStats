using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinStats.Services;

/// <summary>
/// Claude subscription limits, as Claude Code reports them to its status line command.
/// Claude Code starts "WinStats.exe --claude-statusline" for every status line refresh; that short-lived process
/// stores the limits in a file, and the running app reads the file.
/// </summary>
public sealed class ClaudeMonitor
{
    private static string DataFile => Path.Combine(AppInfo.SettingsDir, "claude-limits.json");

    private static string ClaudeSettingsFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    private DateTime _readVersion;
    private ClaudeLimits? _cached;

    /// <summary>The last reported limits; null when nothing was reported yet. Cheap enough to call every second.</summary>
    public ClaudeLimits? Read()
    {
        try
        {
            var info = new FileInfo(DataFile);
            if (!info.Exists) return _cached = null;
            if (info.LastWriteTimeUtc != _readVersion)
            {
                _cached = ClaudeLimits.FromJson(File.ReadAllText(DataFile));
                _readVersion = info.LastWriteTimeUtc;
            }
        }
        catch (IOException)
        {
            // Being written right now: keep the previous value, the next read gets the new one.
        }
        return _cached;
    }

    /// <summary>
    /// The status line mode: reads Claude Code's JSON from standard input, stores the limits and prints one line
    /// for Claude Code to show. Never fails loudly, since its output lands in the user's terminal.
    /// </summary>
    public static int RunStatusLine()
    {
        try
        {
            string input;
            using (var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
            {
                input = reader.ReadToEnd();
            }

            DateTimeOffset now = DateTimeOffset.Now;
            ClaudeLimits? stored = File.Exists(DataFile) ? ClaudeLimits.FromJson(File.ReadAllText(DataFile)) : null;
            ClaudeLimits? reported = ClaudeLimits.FromStatusLine(input, now);
            if (reported is not null)
            {
                stored = reported.MergedOver(stored?.At(now));
                Directory.CreateDirectory(AppInfo.SettingsDir);
                string temp = DataFile + "." + Environment.ProcessId + ".tmp";
                File.WriteAllText(temp, stored.ToJson());
                File.Move(temp, DataFile, overwrite: true); // readers never see a half-written file
            }

            // Before the session's first answer there are no limits in the input; show the last known ones.
            string model = ClaudeLimits.ModelName(input) ?? "";
            string text = (stored is null ? model : (stored with { Model = model }).StatusLineText(now)).Trim();
            using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            output.WriteLine(text.Length > 0 ? text : "WinStats");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    /// <summary>
    /// Registers this exe as Claude Code's status line. A status line the user already had is remembered and put
    /// back by <see cref="Disable"/>; the original settings file is copied once as a backup.
    /// Returns false when Claude Code's settings could not be read or written.
    /// </summary>
    public static bool Enable(Settings settings)
    {
        try
        {
            string file = ClaudeSettingsFile;
            string? json = File.Exists(file) ? File.ReadAllText(file) : null;
            ClaudeSettings.Edit? edit = ClaudeSettings.Enable(json, ClaudeSettings.CommandFor(ShellFriendly(AppInfo.ExePath)));
            if (edit is null) return false;

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string backup = file + ".winstats-backup";
            if (json is not null && !File.Exists(backup)) File.Copy(file, backup);
            File.WriteAllText(file, edit.Json);

            if (edit.PreviousCommand is not null) settings.ClaudePreviousStatusLine = edit.PreviousCommand;
            settings.ShowClaudeLimits = true;
            settings.Save();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Takes this exe out of Claude Code's settings again and restores the earlier status line, if any.</summary>
    public static bool Disable(Settings settings)
    {
        try
        {
            string file = ClaudeSettingsFile;
            if (File.Exists(file))
            {
                string json = File.ReadAllText(file);
                ClaudeSettings.Edit? edit = ClaudeSettings.Disable(json, settings.ClaudePreviousStatusLine);
                if (edit is null) return false;
                if (edit.Json != json) File.WriteAllText(file, edit.Json);
            }
            settings.ClaudePreviousStatusLine = null;
            settings.ShowClaudeLimits = false;
            settings.Save();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Depending on the shell Claude Code uses, a quoted path may not start a program. So a path with spaces is
    /// replaced by its short 8.3 form (no spaces) where Windows provides one.
    /// </summary>
    private static string ShellFriendly(string path)
    {
        if (!path.Contains(' ')) return path;
        var buffer = new StringBuilder(1024);
        uint length = GetShortPathName(path, buffer, (uint)buffer.Capacity);
        return length > 0 && length < buffer.Capacity ? buffer.ToString() : path;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint bufferSize);
}

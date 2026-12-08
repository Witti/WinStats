using System.Text.Json;
using System.Text.Json.Nodes;

namespace WinStats.Core;

/// <summary>
/// Adds WinStats as the status line command to Claude Code's settings.json (the documented way to receive the
/// usage limits) and takes it out again. Everything else in the file is kept.
/// </summary>
public static class ClaudeSettings
{
    /// <summary>The argument that marks a status line command as ours.</summary>
    public const string StatusLineArgument = "--claude-statusline";

    /// <summary>Result of an edit: the new file content and the status line command that was there before, if any.</summary>
    public sealed record Edit(string Json, string? PreviousCommand);

    /// <summary>
    /// The command line Claude Code should run. Forward slashes, because Claude Code may run it through Git Bash,
    /// where backslashes are escape characters; quoted only when the path contains spaces.
    /// </summary>
    public static string CommandFor(string exePath)
    {
        string path = exePath.Replace('\\', '/');
        return (path.Contains(' ') ? $"\"{path}\"" : path) + " " + StatusLineArgument;
    }

    public static bool IsOurs(string? command) =>
        command is not null && command.Contains(StatusLineArgument, StringComparison.OrdinalIgnoreCase);

    /// <summary>The status line command currently configured in <paramref name="json"/>; null when there is none.</summary>
    public static string? CurrentCommand(string? json) =>
        Parse(json)?["statusLine"] is JsonObject line && line["command"] is JsonValue value && value.TryGetValue(out string? command)
            ? command
            : null;

    /// <summary>
    /// Sets our command. Returns null when the file is not a JSON object (then it is left alone).
    /// PreviousCommand is someone else's command that ours replaces, so it can be put back later.
    /// </summary>
    public static Edit? Enable(string? json, string command)
    {
        JsonObject? root = string.IsNullOrWhiteSpace(json) ? new JsonObject() : Parse(json);
        if (root is null) return null;

        string? previous = CurrentCommand(json);
        root["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = command };
        return new Edit(Write(root), IsOurs(previous) ? null : previous);
    }

    /// <summary>
    /// Removes our command, putting <paramref name="previousCommand"/> back if there was one.
    /// A status line that is not ours (the user changed it meanwhile) is not touched.
    /// </summary>
    public static Edit? Disable(string? json, string? previousCommand)
    {
        JsonObject? root = Parse(json);
        if (root is null) return null;
        if (!IsOurs(CurrentCommand(json))) return new Edit(json!, null);

        if (string.IsNullOrWhiteSpace(previousCommand)) root.Remove("statusLine");
        else root["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = previousCommand };
        return new Edit(Write(root), null);
    }

    private static JsonObject? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Write(JsonObject root) =>
        root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }) + "\n";
}

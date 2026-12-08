using System.Text.Json;

namespace WinStats.Core;

/// <summary>One usage window of a Claude subscription: percent used (0-100) and when it starts over.</summary>
public sealed record ClaudeWindow(double UsedPercent, DateTimeOffset ResetsAt);

/// <summary>
/// The limits Claude Code last reported: the 5-hour session window and the weekly window.
/// A window is null when Claude Code did not report it.
/// </summary>
public sealed record ClaudeLimits(ClaudeWindow? FiveHour, ClaudeWindow? Week, DateTimeOffset UpdatedAt, string? Model = null)
{
    /// <summary>
    /// Reads the JSON Claude Code passes to a status line command. The limits are in
    /// rate_limits.five_hour / rate_limits.seven_day, each with used_percentage and resets_at (Unix seconds).
    /// Returns null when the input has no limits (not a Pro/Max plan, or before the session's first answer).
    /// </summary>
    public static ClaudeLimits? FromStatusLine(string json, DateTimeOffset now)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("rate_limits", out JsonElement limits) || limits.ValueKind != JsonValueKind.Object) return null;

            ClaudeWindow? fiveHour = Window(limits, "five_hour"), week = Window(limits, "seven_day");
            if (fiveHour is null && week is null) return null;
            return new ClaudeLimits(fiveHour, week, now, ModelName(json));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The model's display name from status line input, e.g. "Opus"; null when absent.</summary>
    public static string? ModelName(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("model", out JsonElement model) && model.ValueKind == JsonValueKind.Object
                   && model.TryGetProperty("display_name", out JsonElement name) && name.ValueKind == JsonValueKind.String
                ? name.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The limits as they stand at <paramref name="now"/>: a window whose reset time has passed has started over,
    /// so it counts as 0 % (its next reset time is unknown until Claude Code reports again).
    /// </summary>
    public ClaudeLimits At(DateTimeOffset now) => this with { FiveHour = Current(FiveHour, now), Week = Current(Week, now) };

    /// <summary>True when <paramref name="window"/> has started over since it was reported.</summary>
    public static bool HasReset(ClaudeWindow window, DateTimeOffset now) => window.ResetsAt <= now;

    /// <summary>Keeps what an earlier report knew about a window this report lacks; newer data always wins.</summary>
    public ClaudeLimits MergedOver(ClaudeLimits? older) =>
        older is null ? this : this with { FiveHour = FiveHour ?? older.FiveHour, Week = Week ?? older.Week };

    public string ToJson() => JsonSerializer.Serialize(this);

    public static ClaudeLimits? FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ClaudeLimits>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The text WinStats prints as Claude Code's status line, e.g. "Opus · 5h 42% · 7d 18%".</summary>
    public string StatusLineText(DateTimeOffset now)
    {
        ClaudeLimits current = At(now);
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Model)) parts.Add(Model);
        if (current.FiveHour is { } s) parts.Add($"5h {s.UsedPercent:0}%");
        if (current.Week is { } w) parts.Add($"7d {w.UsedPercent:0}%");
        return string.Join(" · ", parts);
    }

    private static ClaudeWindow? Current(ClaudeWindow? window, DateTimeOffset now) =>
        window is null ? null : HasReset(window, now) ? window with { UsedPercent = 0 } : window;

    private static ClaudeWindow? Window(JsonElement limits, string name)
    {
        if (!limits.TryGetProperty(name, out JsonElement window) || window.ValueKind != JsonValueKind.Object) return null;
        if (!window.TryGetProperty("used_percentage", out JsonElement used) || used.ValueKind != JsonValueKind.Number) return null;
        if (!window.TryGetProperty("resets_at", out JsonElement resets) || resets.ValueKind != JsonValueKind.Number) return null;
        if (!resets.TryGetInt64(out long seconds) && !(resets.TryGetDouble(out double d) && (seconds = (long)d) >= 0)) return null;
        if (seconds <= 0 || seconds > 253402300799) return null; // outside what a date can hold
        return new ClaudeWindow(Math.Clamp(used.GetDouble(), 0, 100), DateTimeOffset.FromUnixTimeSeconds(seconds));
    }
}

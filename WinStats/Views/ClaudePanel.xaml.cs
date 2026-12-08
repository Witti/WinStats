using System.Windows;
using System.Windows.Media;

namespace WinStats.Views;

public sealed record ClaudeWindowRow(string Name, string Percent, double Fraction, string Reset, Brush Fill);

/// <summary>Everything the Claude panel shows, already formatted.</summary>
public sealed record ClaudePanelState(
    IReadOnlyList<ClaudeWindowRow> Windows, string Updated, Visibility DataVisibility, Visibility EmptyVisibility)
{
    public static ClaudePanelState From(ClaudeLimits? reported, DateTimeOffset now)
    {
        if (reported is null) return new ClaudePanelState([], "", Visibility.Collapsed, Visibility.Visible);

        ClaudeLimits current = reported.At(now);
        var rows = new List<ClaudeWindowRow>
        {
            Row(Loc.T("Claude_Session"), reported.FiveHour, current.FiveHour, now),
            Row(Loc.T("Claude_Week"), reported.Week, current.Week, now),
        };

        TimeSpan age = now - reported.UpdatedAt;
        string updated = age < TimeSpan.FromMinutes(1) ? Loc.T("Claude_JustNow") : Loc.F("Claude_UpdatedAgo", Readings.Uptime(age));
        return new ClaudePanelState(rows, updated, Visibility.Visible, Visibility.Collapsed);
    }

    private static ClaudeWindowRow Row(string name, ClaudeWindow? reported, ClaudeWindow? current, DateTimeOffset now)
    {
        Theme t = Theme.Current;
        if (reported is null || current is null) return new ClaudeWindowRow(name, "–", 0, Loc.T("Claude_NotReported"), t.Muted);

        double fraction = current.UsedPercent / 100;
        Brush fill = Readings.LoadLevel(fraction) switch { 2 => t.Critical, 1 => t.Warning, _ => t.Primary };
        string reset = ClaudeLimits.HasReset(reported, now)
            ? Loc.T("Claude_HasReset")
            : Loc.F("Claude_ResetsIn", Readings.Uptime(reported.ResetsAt - now));
        return new ClaudeWindowRow(name, Fmt.Percent(fraction), fraction, reset, fill);
    }
}

public partial class ClaudePanel : PopupWindow
{
    public ClaudePanel()
    {
        InitializeComponent();
    }

    public void Update(ClaudePanelState state) => DataContext = state;
}

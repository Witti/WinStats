namespace WinStats.Tests;

public class AlertTrackerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(10);

    private static DateTimeOffset At(double seconds) => Start.AddSeconds(seconds);

    [Fact]
    public void A_short_spike_is_not_reported()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));

        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", true, Hold, At(0)));
        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", true, Hold, At(5)));
        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", false, Hold, At(6)));
    }

    [Fact]
    public void A_condition_that_lasts_is_reported_once()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));
        tracker.Evaluate("gpu", true, Hold, At(0));

        Assert.Equal(AlertChange.Raised, tracker.Evaluate("gpu", true, Hold, At(10)));
        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", true, Hold, At(11)));
        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", true, Hold, At(900)));
    }

    [Fact]
    public void The_end_of_a_reported_condition_is_reported()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));
        tracker.Evaluate("net", true, TimeSpan.Zero, At(0));

        Assert.Equal(AlertChange.Cleared, tracker.Evaluate("net", false, TimeSpan.Zero, At(30)));
        Assert.Equal(AlertChange.None, tracker.Evaluate("net", false, TimeSpan.Zero, At(31)));
    }

    [Fact]
    public void An_interruption_restarts_the_hold_time()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));
        tracker.Evaluate("gpu", true, Hold, At(0));
        tracker.Evaluate("gpu", false, Hold, At(8));
        tracker.Evaluate("gpu", true, Hold, At(9));

        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", true, Hold, At(12)));
        Assert.Equal(AlertChange.Raised, tracker.Evaluate("gpu", true, Hold, At(19)));
    }

    [Fact]
    public void It_stays_quiet_during_the_cooldown()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));
        tracker.Evaluate("gpu", true, TimeSpan.Zero, At(0));   // raised
        tracker.Evaluate("gpu", false, TimeSpan.Zero, At(60)); // cleared

        Assert.Equal(AlertChange.None, tracker.Evaluate("gpu", true, TimeSpan.Zero, At(120)));
        Assert.Equal(AlertChange.Raised, tracker.Evaluate("gpu", true, TimeSpan.Zero, At(601)));
    }

    [Fact]
    public void Conditions_are_tracked_separately()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));

        Assert.Equal(AlertChange.Raised, tracker.Evaluate("drive:C", true, TimeSpan.Zero, At(0)));
        Assert.Equal(AlertChange.Raised, tracker.Evaluate("drive:D", true, TimeSpan.Zero, At(0)));
    }

    [Fact]
    public void A_forgotten_condition_starts_over()
    {
        var tracker = new AlertTracker(TimeSpan.FromMinutes(10));
        tracker.Evaluate("drive:E", true, TimeSpan.Zero, At(0));

        tracker.Forget(key => key == "drive:E");

        Assert.Equal(AlertChange.Raised, tracker.Evaluate("drive:E", true, TimeSpan.Zero, At(5)));
    }
}

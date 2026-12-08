namespace WinStats.Tests;

public class TrafficLedgerTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    [Fact]
    public void Adds_up_traffic_of_a_day()
    {
        var ledger = new TrafficLedger();
        ledger.Add(Today, 100, 1000);
        ledger.Add(Today, 50, 500);

        Assert.Equal(new TrafficTotal(150, 1500), ledger.Day(Today));
        Assert.Equal(1650, ledger.Day(Today).Sum);
        Assert.Equal(default, ledger.Day(Today.AddDays(-1)));
    }

    [Fact]
    public void Ignores_empty_and_negative_amounts()
    {
        var ledger = new TrafficLedger();
        ledger.Add(Today, 0, 0);
        ledger.Add(Today, -5, 10);

        Assert.Equal(new TrafficTotal(0, 10), ledger.Day(Today));
        Assert.Single(ledger.Days);
    }

    [Fact]
    public void Month_covers_the_calendar_month_only()
    {
        var ledger = new TrafficLedger();
        ledger.Add(new DateOnly(2026, 11, 30), 1, 1);
        ledger.Add(new DateOnly(2026, 12, 1), 10, 100);
        ledger.Add(Today, 20, 200);
        ledger.Add(new DateOnly(2027, 1, 1), 5, 5);

        Assert.Equal(new TrafficTotal(30, 300), ledger.Month(Today));
    }

    [Fact]
    public void Last_days_are_oldest_first_with_gaps_as_zero()
    {
        var ledger = new TrafficLedger();
        ledger.Add(Today, 3, 30);
        ledger.Add(Today.AddDays(-2), 1, 10);

        IReadOnlyList<TrafficTotal> days = ledger.LastDays(Today, 4);

        Assert.Equal([default, new TrafficTotal(1, 10), default, new TrafficTotal(3, 30)], days);
    }

    [Fact]
    public void Top_apps_sum_over_the_month_and_are_ordered()
    {
        var ledger = new TrafficLedger();
        ledger.AddApp(Today, "browser", 10, 500);
        ledger.AddApp(Today.AddDays(-3), "browser", 5, 300);
        ledger.AddApp(Today, "game", 100, 2000);
        ledger.AddApp(new DateOnly(2026, 11, 20), "old", 9999, 9999);

        var top = ledger.TopApps(Today, 5);

        Assert.Equal(["game", "browser"], top.Select(t => t.App));
        Assert.Equal(new TrafficTotal(15, 800), top[1].Total);
    }

    [Fact]
    public void Top_apps_are_limited()
    {
        var ledger = new TrafficLedger();
        foreach (int i in Enumerable.Range(1, 10)) ledger.AddApp(Today, $"app{i}", i, i);
        Assert.Equal(3, ledger.TopApps(Today, 3).Count);
    }

    [Fact]
    public void Prune_drops_old_days_and_small_apps_of_past_days()
    {
        var ledger = new TrafficLedger();
        ledger.Add(Today.AddDays(-401), 1, 1);
        ledger.Add(Today.AddDays(-400), 2, 2);
        foreach (int i in Enumerable.Range(1, 5))
        {
            ledger.AddApp(Today.AddDays(-1), $"app{i}", i, 0);
            ledger.AddApp(Today, $"app{i}", i, 0);
        }

        ledger.Prune(Today, keepDays: 400, appsPerDay: 2);

        Assert.Equal(default, ledger.Day(Today.AddDays(-401)));
        Assert.Equal(new TrafficTotal(2, 2), ledger.Day(Today.AddDays(-400)));
        Assert.Equal(["app4", "app5"], ledger.Days["2026-12-07"].Apps.Keys.Order());
        Assert.Equal(5, ledger.Days["2026-12-08"].Apps.Count); // today is still being counted
    }

    [Fact]
    public void Survives_being_stored_and_read_back()
    {
        var ledger = new TrafficLedger();
        ledger.Add(Today, 150, 1500);
        ledger.AddApp(Today, "browser", 10, 500);

        TrafficLedger copy = TrafficLedger.FromJson(ledger.ToJson());

        Assert.Equal(new TrafficTotal(150, 1500), copy.Day(Today));
        Assert.Equal(new TrafficTotal(10, 500), copy.TopApps(Today, 1)[0].Total);
        copy.Add(Today.AddDays(-1), 1, 1); // still sorted and usable after loading
        Assert.Equal(["2026-12-07", "2026-12-08"], copy.Days.Keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("{ \"Days\": null }")]
    [InlineData("[]")]
    public void A_missing_or_damaged_file_starts_empty(string? json)
    {
        Assert.Empty(TrafficLedger.FromJson(json).Days);
    }

    [Fact]
    public void Entries_that_are_not_dates_are_dropped_on_load()
    {
        TrafficLedger ledger = TrafficLedger.FromJson("""{ "Days": { "2026-12-08": { "Up": 1, "Down": 2 }, "nonsense": { "Up": 9, "Down": 9 } } }""");
        Assert.Equal(["2026-12-08"], ledger.Days.Keys);
    }
}

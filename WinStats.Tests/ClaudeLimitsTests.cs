namespace WinStats.Tests;

public class ClaudeLimitsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static string Input(string rateLimits, string model = "Opus") =>
        $$"""{ "session_id": "abc", "model": { "id": "x", "display_name": "{{model}}" }, "rate_limits": {{rateLimits}} }""";

    private static long Unix(DateTimeOffset time) => time.ToUnixTimeSeconds();

    [Fact]
    public void Reads_both_windows_from_status_line_input()
    {
        string json = Input($$"""
            { "five_hour": { "used_percentage": 42.5, "resets_at": {{Unix(Now.AddHours(2))}} },
              "seven_day": { "used_percentage": 18, "resets_at": {{Unix(Now.AddDays(3))}} } }
            """);

        ClaudeLimits? limits = ClaudeLimits.FromStatusLine(json, Now);

        Assert.NotNull(limits);
        Assert.Equal(new ClaudeWindow(42.5, Now.AddHours(2)), limits.FiveHour);
        Assert.Equal(new ClaudeWindow(18, Now.AddDays(3)), limits.Week);
        Assert.Equal(Now, limits.UpdatedAt);
        Assert.Equal("Opus", limits.Model);
    }

    [Fact]
    public void One_window_may_be_missing()
    {
        string json = Input($$"""{ "seven_day": { "used_percentage": 18, "resets_at": {{Unix(Now.AddDays(3))}} } }""");

        ClaudeLimits? limits = ClaudeLimits.FromStatusLine(json, Now);

        Assert.NotNull(limits);
        Assert.Null(limits.FiveHour);
        Assert.NotNull(limits.Week);
    }

    [Theory]
    [InlineData("""{ "model": { "display_name": "Opus" } }""")] // no subscription, or before the first answer
    [InlineData("""{ "rate_limits": {} }""")]
    [InlineData("""{ "rate_limits": { "five_hour": { "used_percentage": "many" } } }""")]
    [InlineData("""{ "rate_limits": { "five_hour": { "used_percentage": 10, "resets_at": -5 } } }""")]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("[]")]
    public void Input_without_usable_limits_gives_nothing(string json)
    {
        Assert.Null(ClaudeLimits.FromStatusLine(json, Now));
    }

    [Theory]
    [InlineData(140, 100)]
    [InlineData(-3, 0)]
    public void Percentages_are_kept_between_0_and_100(double reported, double expected)
    {
        string json = Input($$"""{ "five_hour": { "used_percentage": {{reported}}, "resets_at": {{Unix(Now.AddHours(1))}} } }""");
        Assert.Equal(expected, ClaudeLimits.FromStatusLine(json, Now)!.FiveHour!.UsedPercent);
    }

    [Fact]
    public void A_window_past_its_reset_counts_as_empty()
    {
        var limits = new ClaudeLimits(new ClaudeWindow(90, Now.AddHours(-1)), new ClaudeWindow(40, Now.AddDays(2)), Now.AddHours(-3));

        ClaudeLimits current = limits.At(Now);

        Assert.Equal(0, current.FiveHour!.UsedPercent);
        Assert.Equal(40, current.Week!.UsedPercent);
        Assert.True(ClaudeLimits.HasReset(limits.FiveHour!, Now));
        Assert.False(ClaudeLimits.HasReset(limits.Week!, Now));
    }

    [Fact]
    public void A_newer_report_keeps_a_window_only_the_older_one_had()
    {
        var older = new ClaudeLimits(new ClaudeWindow(50, Now.AddHours(1)), new ClaudeWindow(40, Now.AddDays(2)), Now.AddMinutes(-10));
        var newer = new ClaudeLimits(new ClaudeWindow(55, Now.AddHours(1)), null, Now);

        ClaudeLimits merged = newer.MergedOver(older);

        Assert.Equal(55, merged.FiveHour!.UsedPercent);
        Assert.Equal(40, merged.Week!.UsedPercent);
        Assert.Equal(Now, merged.UpdatedAt);
        Assert.Same(newer, newer.MergedOver(null));
    }

    [Fact]
    public void Survives_being_stored_and_read_back()
    {
        var limits = new ClaudeLimits(new ClaudeWindow(42.5, Now.AddHours(2)), null, Now, "Sonnet");
        Assert.Equal(limits, ClaudeLimits.FromJson(limits.ToJson()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    public void A_damaged_file_reads_as_no_data(string json)
    {
        Assert.Null(ClaudeLimits.FromJson(json));
    }

    [Fact]
    public void Status_line_text_names_model_and_both_windows()
    {
        var limits = new ClaudeLimits(new ClaudeWindow(42.4, Now.AddHours(2)), new ClaudeWindow(18, Now.AddDays(3)), Now, "Opus");
        Assert.Equal("Opus · 5h 42% · 7d 18%", limits.StatusLineText(Now));
    }

    [Fact]
    public void Status_line_text_shows_a_reset_window_as_zero_and_skips_missing_parts()
    {
        var limits = new ClaudeLimits(new ClaudeWindow(90, Now.AddMinutes(-1)), null, Now.AddHours(-1));
        Assert.Equal("5h 0%", limits.StatusLineText(Now));
    }

    [Fact]
    public void Model_name_is_optional()
    {
        Assert.Null(ClaudeLimits.ModelName("""{ "rate_limits": {} }"""));
        Assert.Null(ClaudeLimits.ModelName("nonsense"));
    }
}

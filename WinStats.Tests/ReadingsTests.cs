namespace WinStats.Tests;

public class ReadingsTests
{
    private const long Gb = 1024L * 1024 * 1024;

    [Theory]
    [InlineData(0.50, 20, 40, MemoryPressure.Normal)]
    [InlineData(0.79, 31, 40, MemoryPressure.Normal)]
    [InlineData(0.80, 10, 40, MemoryPressure.Elevated)]
    [InlineData(0.50, 32, 40, MemoryPressure.Elevated)] // commit charge 80 %
    [InlineData(0.90, 10, 40, MemoryPressure.Critical)]
    [InlineData(0.50, 36, 40, MemoryPressure.Critical)] // commit charge 90 %
    public void Memory_pressure_takes_the_worse_of_load_and_commit(double load, long committedGb, long limitGb, MemoryPressure expected)
    {
        Assert.Equal(expected, Readings.ClassifyMemory(load, committedGb * Gb, limitGb * Gb));
    }

    [Fact]
    public void Unknown_commit_limit_only_looks_at_the_load()
    {
        Assert.Equal(MemoryPressure.Normal, Readings.ClassifyMemory(0.5, 10 * Gb, 0));
    }

    [Theory]
    [InlineData("en", MemoryPressure.Normal, "Normal")]
    [InlineData("en", MemoryPressure.Elevated, "Elevated")]
    [InlineData("en", MemoryPressure.Critical, "Critical")]
    [InlineData("de", MemoryPressure.Critical, "Kritisch")]
    [InlineData("fr", MemoryPressure.Elevated, "Élevée")]
    [InlineData("es", MemoryPressure.Critical, "Crítica")]
    public void Memory_pressure_label_follows_the_ui_language(string language, MemoryPressure pressure, string text)
    {
        using var _ = CultureScope.Of(language);
        Assert.Equal(text, Readings.MemoryPressureText(pressure));
    }

    [Theory]
    [InlineData(0, 0, 12, "12 min")]
    [InlineData(0, 3, 5, "3 h 5 min")]
    [InlineData(4, 10, 59, "4 d 10 h")]
    [InlineData(1, 0, 0, "1 d 0 h")]
    public void Uptime_shows_the_two_largest_units(int days, int hours, int minutes, string expected)
    {
        using var _ = CultureScope.Of("en");
        Assert.Equal(expected, Readings.Uptime(new TimeSpan(days, hours, minutes, 0)));
    }

    [Theory]
    [InlineData("de", "4 T 10 Std")]
    [InlineData("fr", "4 j 10 h")]
    public void Uptime_is_translated(string language, string expected)
    {
        using var _ = CultureScope.Of(language);
        Assert.Equal(expected, Readings.Uptime(new TimeSpan(4, 10, 0, 0)));
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.749, 0)]
    [InlineData(0.75, 1)]
    [InlineData(0.899, 1)]
    [InlineData(0.90, 2)]
    [InlineData(1.0, 2)]
    public void Load_level_switches_at_75_and_90_percent(double load, int level)
    {
        Assert.Equal(level, Readings.LoadLevel(load));
    }
}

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
    [InlineData(MemoryPressure.Normal, "Normal")]
    [InlineData(MemoryPressure.Elevated, "Erhöht")]
    [InlineData(MemoryPressure.Critical, "Kritisch")]
    public void Memory_pressure_has_a_german_label(MemoryPressure pressure, string text)
    {
        Assert.Equal(text, Readings.MemoryPressureText(pressure));
    }

    [Theory]
    [InlineData(0, 0, 12, "12 Min")]
    [InlineData(0, 3, 5, "3 Std 5 Min")]
    [InlineData(4, 10, 59, "4 T 10 Std")]
    [InlineData(1, 0, 0, "1 T 0 Std")]
    public void Uptime_shows_the_two_largest_units(int days, int hours, int minutes, string expected)
    {
        Assert.Equal(expected, Readings.Uptime(new TimeSpan(days, hours, minutes, 0)));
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

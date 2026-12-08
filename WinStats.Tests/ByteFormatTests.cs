namespace WinStats.Tests;

public class ByteFormatTests
{
    // English units with a German number format: the two are independent (UI language vs. regional format).
    [Theory]
    [InlineData(0, "0", "B")]
    [InlineData(512, "512", "B")]
    [InlineData(1023, "1023", "B")]
    [InlineData(1024, "1,0", "KB")]
    [InlineData(1536, "1,5", "KB")]
    [InlineData(150 * 1024, "150", "KB")]
    [InlineData(5L * 1024 * 1024, "5,0", "MB")]
    [InlineData(3L * 1024 * 1024 * 1024, "3,0", "GB")]
    [InlineData(2L * 1024 * 1024 * 1024 * 1024, "2,0", "TB")]
    public void Split_picks_the_largest_fitting_unit(long bytes, string value, string unit)
    {
        using var _ = CultureScope.Of("en", "de-AT");
        Assert.Equal((value, unit), ByteFormat.Split(bytes));
    }

    [Fact]
    public void Split_uses_the_regional_decimal_separator()
    {
        using var _ = CultureScope.Of("en", "en-US");
        Assert.Equal(("1.5", "KB"), ByteFormat.Split(1536));
    }

    [Fact]
    public void Split_uses_french_units_in_french()
    {
        using var _ = CultureScope.Of("fr");
        Assert.Equal(("1,5", "Ko"), ByteFormat.Split(1536));
        Assert.Equal("o", ByteFormat.Split(10).Unit);
        Assert.Equal("Go", ByteFormat.Split(3L * 1024 * 1024 * 1024).Unit);
    }

    [Fact]
    public void Split_shows_three_digit_values_without_decimals()
    {
        using var _ = CultureScope.Of("en");
        Assert.Equal(("123", "MB"), ByteFormat.Split(123.4 * 1024 * 1024));
    }

    [Fact]
    public void Split_stays_in_terabytes_for_huge_values()
    {
        using var _ = CultureScope.Of("en");
        Assert.Equal("TB", ByteFormat.Split(5000.0 * 1024 * 1024 * 1024 * 1024).Unit);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void Split_treats_invalid_values_as_zero(double bytes)
    {
        using var _ = CultureScope.Of("en");
        Assert.Equal(("0", "B"), ByteFormat.Split(bytes));
    }

    [Fact]
    public void Size_and_rate_join_value_and_unit()
    {
        using var _ = CultureScope.Of("en", "en-US");
        Assert.Equal("1.5 KB", ByteFormat.Size(1536));
        Assert.Equal("2.0 MB/s", ByteFormat.Rate(2 * 1024 * 1024));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1000, "0")]
    [InlineData(12 * 1024, "12K")]
    [InlineData(999 * 1024, "999K")]
    [InlineData(1.4 * 1024 * 1024, "1.4M")]
    [InlineData(230.0 * 1024 * 1024, "230M")]
    [InlineData(2.0 * 1024 * 1024 * 1024, "2.0G")]
    public void Compact_fits_into_four_characters_with_a_dot(double rate, string expected)
    {
        // The tray icon always uses a dot and K/M/G, whatever the language.
        using var _ = CultureScope.Of("fr");
        string text = ByteFormat.Compact(rate);
        Assert.Equal(expected, text);
        Assert.True(text.Length <= 4);
    }
}

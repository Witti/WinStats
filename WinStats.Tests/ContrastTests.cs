namespace WinStats.Tests;

public class ContrastTests
{
    [Fact]
    public void Luminance_runs_from_black_to_white()
    {
        Assert.Equal(0, Contrast.Luminance(new Rgb(0, 0, 0)), precision: 6);
        Assert.Equal(1, Contrast.Luminance(new Rgb(255, 255, 255)), precision: 6);
    }

    [Fact]
    public void Green_counts_more_than_blue()
    {
        Assert.True(Contrast.Luminance(new Rgb(0, 255, 0)) > Contrast.Luminance(new Rgb(0, 0, 255)));
    }

    [Fact]
    public void Dark_colours_stay_as_they_are()
    {
        var red = Rgb.FromHex(0xD70015);
        Assert.Equal(red, Contrast.ForLightBackground(red));
    }

    [Theory]
    [InlineData(0x64D2FF)] // light cyan
    [InlineData(0x30D158)] // green
    [InlineData(0xFFD60A)] // yellow
    [InlineData(0xE5E5EA)] // light grey
    public void Light_colours_are_darkened_until_readable(int hex)
    {
        Rgb result = Contrast.ForLightBackground(Rgb.FromHex(hex));
        Assert.True(Contrast.Luminance(result) <= 0.4, $"luminance {Contrast.Luminance(result):0.00}");
    }

    [Fact]
    public void Darkening_keeps_the_hue()
    {
        Rgb original = Rgb.FromHex(0x64D2FF);
        Rgb result = Contrast.ForLightBackground(original);
        // Every channel is scaled by the same factor, so their ratios stay (within rounding).
        Assert.Equal((double)original.G / original.B, (double)result.G / result.B, precision: 1);
        Assert.True(result.R <= original.R && result.G <= original.G && result.B <= original.B);
    }

    [Fact]
    public void FromHex_reads_red_green_blue()
    {
        Assert.Equal(new Rgb(0x0A, 0x84, 0xFF), Rgb.FromHex(0x0A84FF));
    }
}

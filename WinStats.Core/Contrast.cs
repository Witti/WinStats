namespace WinStats.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static Rgb FromHex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}

/// <summary>Colour maths for the themes.</summary>
public static class Contrast
{
    /// <summary>Relative luminance as defined by WCAG, 0 (black) to 1 (white).</summary>
    public static double Luminance(Rgb c) =>
        0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);

    /// <summary>
    /// Darkens the colour step by step (keeping its hue) until its luminance is at most <paramref name="maxLuminance"/>,
    /// so light accent colours stay readable on a near-white panel. Dark colours are returned unchanged.
    /// </summary>
    public static Rgb ForLightBackground(Rgb c, double maxLuminance = 0.4)
    {
        double factor = 1;
        Rgb result = c;
        while (Luminance(result) > maxLuminance && factor > 0.3)
        {
            factor -= 0.05;
            result = new Rgb((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));
        }
        return result;
    }

    private static double Channel(byte v)
    {
        double s = v / 255.0;
        return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}

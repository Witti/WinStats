using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace WinStats.Views;

/// <summary>
/// The six accent colours of a palette. Primary is used for download, reads, user time and fill levels;
/// Secondary for upload, writes and system time.
/// </summary>
public sealed record Palette(
    string Id, string NameKey, Color Primary, Color Secondary, Color Performance, Color Efficiency, Color Modified, Color Standby)
{
    /// <summary>
    /// Hand-picked colours for light mode. Without it the dark-mode colours are darkened automatically,
    /// which works for saturated colours but makes greys collapse into one.
    /// </summary>
    public Palette? Light { get; init; }

    /// <summary>The palette's name in the UI language.</summary>
    public string Name => Loc.T(NameKey);
}

/// <summary>
/// Current colours of the app. Panels bind to them through application resources (DynamicResource);
/// charts and code read <see cref="Current"/>. All brushes are frozen, so background threads can use them.
/// </summary>
public sealed class Theme
{
    public static readonly IReadOnlyList<Palette> Palettes =
    [
        new("standard", "Palette_Standard", Rgb(0x0A84FF), Rgb(0xFF453A), Rgb(0xBF5AF2), Rgb(0x30D158), Rgb(0xFF9F0A), Rgb(0x64D2FF)),
        new("ocean", "Palette_Ocean", Rgb(0x00C7BE), Rgb(0x5E5CE6), Rgb(0x64D2FF), Rgb(0x0A84FF), Rgb(0xFFD60A), Rgb(0x9DE8FF)),
        new("sunset", "Palette_Sunset", Rgb(0xFF9F0A), Rgb(0xFF375F), Rgb(0xFF6FA8), Rgb(0xFFD60A), Rgb(0xBF5AF2), Rgb(0xFFC48A)),
        new("forest", "Palette_Forest", Rgb(0x34C759), Rgb(0xC69C6D), Rgb(0x30B0C7), Rgb(0x9BD770), Rgb(0xFF9F0A), Rgb(0xB8E6A0)),
        new("lavender", "Palette_Lavender", Rgb(0xBF5AF2), Rgb(0xFF6482), Rgb(0x8E7CFF), Rgb(0x64D2FF), Rgb(0xFF9F0A), Rgb(0xDCC2FC)),
        new("mono", "Palette_Mono", Rgb(0xE5E5EA), Rgb(0x8E8E93), Rgb(0xC7C7CC), Rgb(0xAEAEB2), Rgb(0xC7C7CC), Rgb(0x7C7C80))
        {
            Light = new("mono", "Palette_Mono", Rgb(0x3A3A3C), Rgb(0x9A9AA0), Rgb(0x48484A), Rgb(0x8E8E93), Rgb(0x636366), Rgb(0xAEAEB2)),
        },
    ];

    /// <summary>Palette id that takes its main colour from the Windows accent colour.</summary>
    public const string AccentPaletteId = "accent";

    public static Theme Current { get; private set; } = Create(false, Palettes[0]);

    /// <summary>Raised on the UI thread after the theme changed.</summary>
    public static event Action? Changed;

    public bool IsLight { get; private init; }
    public Palette Palette { get; private init; } = Palettes[0];

    public Brush Background { get; private init; } = null!;
    public Brush Border { get; private init; } = null!;
    public Brush Text { get; private init; } = null!;
    public Brush Muted { get; private init; } = null!;
    public Brush Line { get; private init; } = null!;
    public Brush Track { get; private init; } = null!;
    public Brush ButtonBackground { get; private init; } = null!;
    public Brush ButtonHover { get; private init; } = null!;
    public Brush ButtonBorder { get; private init; } = null!;
    public Brush Primary { get; private init; } = null!;
    public Brush Secondary { get; private init; } = null!;
    public Brush Performance { get; private init; } = null!;
    public Brush Efficiency { get; private init; } = null!;
    public Brush Modified { get; private init; } = null!;
    public Brush Standby { get; private init; } = null!;
    public Brush Warning { get; private init; } = null!;
    public Brush Critical { get; private init; } = null!;
    public Brush Online { get; private init; } = null!;

    /// <summary>Text and knobs on an accent-coloured surface: white, or near-black on light accents.</summary>
    public Brush OnAccent { get; private init; } = null!;
    public Pen LinePen { get; private init; } = null!;
    public double ShadowOpacity { get; private init; }

    /// <summary>Upload/download colours for the tray icon, which sits on the taskbar rather than on a panel.</summary>
    public System.Drawing.Color TrayPrimary => ToDrawing(Palette.Primary);
    public System.Drawing.Color TraySecondary => ToDrawing(Palette.Secondary);

    /// <summary>Resolves the mode ("System", "Dark", "Light") and palette id, then updates all resources. UI thread only.</summary>
    public static void Apply(string mode, string paletteId)
    {
        bool light = mode switch
        {
            "Light" => true,
            "Dark" => false,
            _ => WindowsAppsUseLightTheme(),
        };
        Current = Create(light, ResolvePalette(paletteId));

        ResourceDictionary r = Application.Current.Resources;
        r["PanelBackground"] = Current.Background;
        r["PanelBorder"] = Current.Border;
        r["Text"] = Current.Text;
        r["Muted"] = Current.Muted;
        r["Line"] = Current.Line;
        r["Free"] = Current.Track;
        r["ButtonBackground"] = Current.ButtonBackground;
        r["ButtonHover"] = Current.ButtonHover;
        r["ButtonBorder"] = Current.ButtonBorder;
        r["Download"] = r["User"] = r["Memory"] = Current.Primary;
        r["Upload"] = r["System"] = Current.Secondary;
        r["Performance"] = Current.Performance;
        r["Efficiency"] = Current.Efficiency;
        r["Modified"] = Current.Modified;
        r["Standby"] = Current.Standby;
        r["Accent"] = Current.Primary;
        r["OnAccent"] = Current.OnAccent;
        var shadow = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = Current.ShadowOpacity };
        shadow.Freeze();
        r["PanelShadow"] = shadow;

        Changed?.Invoke();
    }

    /// <summary>The palette with this id (the accent palette resolved to the current Windows accent colour).</summary>
    public static Palette PaletteFor(string id) => ResolvePalette(id);

    private static Palette ResolvePalette(string id)
    {
        if (id == AccentPaletteId)
        {
            Palette standard = Palettes[0];
            return standard with { Id = AccentPaletteId, NameKey = "Palette_Accent", Primary = WindowsAccentColor() };
        }
        return Palettes.FirstOrDefault(p => p.Id == id) ?? Palettes[0];
    }

    private static Theme Create(bool light, Palette palette)
    {
        // On a light background, light accent colours are darkened until they have enough contrast,
        // unless the palette brings its own light-mode colours.
        Palette colors = light && palette.Light is { } own ? own : palette;
        Color Accent(Color c) => light && palette.Light is null ? ForLightBackground(c) : c;
        Color primary = Accent(colors.Primary);
        bool lightAccent = Contrast.Luminance(new Rgb(primary.R, primary.G, primary.B)) > 0.45;

        return new Theme
        {
            IsLight = light,
            Palette = palette,
            Background = Frozen(light ? Rgb(0xF7F7F9) : Rgb(0x2C2C2E)),
            Border = Frozen(light ? Rgb(0xD1D1D6) : Rgb(0x4A4A4E)),
            Text = Frozen(light ? Rgb(0x1C1C1E) : Rgb(0xF2F2F7)),
            Muted = Frozen(light ? Rgb(0x6E6E73) : Rgb(0x9A9AA0)),
            Line = Frozen(light ? Rgb(0xE0E0E4) : Rgb(0x3F3F43)),
            Track = Frozen(light ? Rgb(0xE3E3E8) : Rgb(0x48484C)),
            ButtonBackground = Frozen(light ? Rgb(0xFFFFFF) : Rgb(0x3A3A3D)),
            ButtonHover = Frozen(light ? Rgb(0xEDEDF0) : Rgb(0x4A4A4E)),
            ButtonBorder = Frozen(light ? Rgb(0xC7C7CC) : Rgb(0x5A5A5E)),
            Primary = Frozen(Accent(colors.Primary)),
            Secondary = Frozen(Accent(colors.Secondary)),
            Performance = Frozen(Accent(colors.Performance)),
            Efficiency = Frozen(Accent(colors.Efficiency)),
            Modified = Frozen(Accent(colors.Modified)),
            Standby = Frozen(Accent(colors.Standby)),
            Warning = Frozen(light ? Rgb(0xC76E00) : Rgb(0xFF9F0A)),
            Critical = Frozen(light ? Rgb(0xD70015) : Rgb(0xFF453A)),
            Online = Frozen(light ? Rgb(0x248A3D) : Rgb(0x30D158)),
            OnAccent = Frozen(lightAccent ? Rgb(0x1C1C1E) : Rgb(0xFFFFFF)),
            LinePen = FrozenPen(light ? Rgb(0xE0E0E4) : Rgb(0x3F3F43)),
            ShadowOpacity = light ? 0.18 : 0.45,
        };
    }

    /// <summary>A palette colour for a surface outside the panels (e.g. the taskbar), adjusted for that surface's brightness.</summary>
    public static Brush AccentBrush(Color color, bool lightBackground) =>
        Frozen(lightBackground ? ForLightBackground(color) : color);

    private static Color ForLightBackground(Color c)
    {
        Rgb dark = Contrast.ForLightBackground(new Rgb(c.R, c.G, c.B));
        return Color.FromRgb(dark.R, dark.G, dark.B);
    }

    public static bool WindowsAppsUseLightTheme() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int i && i == 1;

    private static Color WindowsAccentColor()
    {
        // Stored as 0xAABBGGRR.
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr)
        {
            return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
        }
        return Palettes[0].Primary;
    }

    private static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static System.Drawing.Color ToDrawing(Color c) => System.Drawing.Color.FromArgb(c.R, c.G, c.B);

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color)
    {
        var pen = new Pen(Frozen(color), 1);
        pen.Freeze();
        return pen;
    }
}

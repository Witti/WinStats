using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace WinStats.Views;

public readonly record struct Segment(double Fraction, Brush Brush);

/// <summary>Drawing helpers for the charts; colours always come from the current theme.</summary>
internal static class Paint
{
    public static Brush Track => Theme.Current.Track;
    public static Brush Muted => Theme.Current.Muted;
    public static Brush Text => Theme.Current.Text;
    public static Pen Grid => Theme.Current.LinePen;
    public static readonly Typeface Font = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    public static readonly Typeface BoldFont = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static FormattedText Label(Visual visual, string text, double size, Brush brush, bool bold = false) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? BoldFont : Font, size, brush,
            VisualTreeHelper.GetDpi(visual).PixelsPerDip);
}

/// <summary>Ring gauge with coloured segments and the total in the middle.</summary>
public sealed class DonutGauge : FrameworkElement
{
    private IReadOnlyList<Segment> _segments = [];
    private string _center = "";

    public double Thickness { get; set; } = 9;

    public void SetData(IReadOnlyList<Segment> segments, string centerText)
    {
        _segments = segments;
        _center = centerText;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = (size - Thickness) / 2;

        var track = new Pen(Paint.Track, Thickness);
        dc.DrawEllipse(null, track, center, radius, radius);

        double start = 0;
        foreach (Segment segment in _segments)
        {
            double sweep = Math.Clamp(segment.Fraction, 0, 1 - start);
            if (sweep > 0.002) dc.DrawGeometry(null, new Pen(segment.Brush, Thickness), Arc(center, radius, start, sweep));
            start += sweep;
        }

        FormattedText text = Paint.Label(this, _center, size * 0.2, Paint.Text, bold: true);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    /// <summary>Arc clockwise from 12 o'clock; start and sweep as fractions of the full circle.</summary>
    private static Geometry Arc(Point center, double radius, double start, double sweep)
    {
        if (sweep >= 0.9999) return new EllipseGeometry(center, radius, radius);
        Point At(double fraction)
        {
            double angle = fraction * 2 * Math.PI - Math.PI / 2;
            return new Point(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(At(start), false, false);
            ctx.ArcTo(At(start + sweep), new Size(radius, radius), 0, sweep > 0.5, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }
}

/// <summary>Bar history of values between 0 and 1, optionally with a second series stacked below the first.</summary>
public sealed class UsageChart : FrameworkElement
{
    private double[] _top = [], _bottom = [];

    /// <summary>Set by the panel on every update, so a theme change takes effect within a second.</summary>
    public Brush TopBrush { get; set; } = Paint.Text;
    public Brush? BottomBrush { get; set; }

    /// <summary>Text for the top of the scale; the default is "100 %".</summary>
    public string? ScaleLabel { get; set; }

    /// <summary><paramref name="total"/> is the full bar; <paramref name="part"/> (optional) the share drawn in BottomBrush.</summary>
    public void SetData(double[] total, double[]? part = null)
    {
        _top = total;
        _bottom = part ?? [];
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        for (int i = 1; i < 4; i++)
        {
            double y = Math.Round(height * i / 4) + 0.5;
            dc.DrawLine(Paint.Grid, new Point(0, y), new Point(width, y));
        }

        int count = _top.Length;
        if (count > 0)
        {
            double step = width / count;
            double barWidth = Math.Max(1, step - 0.6);
            for (int i = 0; i < count; i++)
            {
                double x = i * step;
                double total = Math.Clamp(_top[i], 0, 1) * height;
                double part = i < _bottom.Length && BottomBrush is not null ? Math.Clamp(_bottom[i], 0, _top[i]) * height : 0;
                if (total - part >= 0.5) dc.DrawRectangle(TopBrush, null, new Rect(x, height - total, barWidth, total - part));
                if (part >= 0.5) dc.DrawRectangle(BottomBrush, null, new Rect(x, height - part, barWidth, part));
            }
        }

        FormattedText label = Paint.Label(this, ScaleLabel ?? Fmt.Percent(1), 9, Paint.Muted);
        dc.DrawText(label, new Point(0, 0));
    }
}

/// <summary>One thin vertical bar per logical processor.</summary>
public sealed class CoreBars : FrameworkElement
{
    private IReadOnlyList<(double Usage, Brush Brush)> _cores = [];

    public void SetData(IReadOnlyList<(double Usage, Brush Brush)> cores)
    {
        _cores = cores;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        int count = _cores.Count;
        if (width <= 0 || height <= 0 || count == 0) return;

        const double gap = 3;
        double barWidth = Math.Max(2, (width - gap * (count - 1)) / count);
        for (int i = 0; i < count; i++)
        {
            double x = i * (barWidth + gap);
            var track = new Rect(x, 0, barWidth, height);
            dc.DrawRoundedRectangle(Paint.Track, null, track, 1.5, 1.5);
            double filled = Math.Clamp(_cores[i].Usage, 0, 1) * height;
            if (filled >= 0.5) dc.DrawRoundedRectangle(_cores[i].Brush, null, new Rect(x, height - filled, barWidth, filled), 1.5, 1.5);
        }
    }
}

/// <summary>Thin horizontal fill bar, bindable for use in list templates.</summary>
public sealed class Meter : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Meter), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Meter), new FrameworkPropertyMetadata(Paint.Text, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        double radius = height / 2;
        dc.DrawRoundedRectangle(Paint.Track, null, new Rect(0, 0, width, height), radius, radius);
        double filled = Math.Clamp(Value, 0, 1) * width;
        if (filled >= 1) dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Math.Max(filled, height), height), radius, radius);
    }
}

/// <summary>Horizontal bar split into coloured parts (e.g. RAM composition).</summary>
public sealed class CompositionBar : FrameworkElement
{
    private IReadOnlyList<Segment> _segments = [];

    public void SetData(IReadOnlyList<Segment> segments)
    {
        _segments = segments;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), 3, 3));
        dc.DrawRectangle(Paint.Track, null, new Rect(0, 0, width, height));
        double x = 0;
        foreach (Segment segment in _segments)
        {
            double w = Math.Clamp(segment.Fraction, 0, 1) * width;
            if (w >= 0.5) dc.DrawRectangle(segment.Brush, null, new Rect(x, 0, w, height));
            x += w;
        }
        dc.Pop();
    }
}

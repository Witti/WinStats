using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>Mirrored bar chart: upload grows up from the middle, download grows down.</summary>
public sealed class HistoryChart : FrameworkElement
{
    private const double MinimumScale = 10 * 1024; // keeps idle chatter from filling the chart

    private static Brush UploadBrush => Theme.Current.Secondary;
    private static Brush DownloadBrush => Theme.Current.Primary;
    private static Brush LabelBrush => Theme.Current.Muted;
    private static Pen AxisPen => Theme.Current.LinePen;
    private static readonly Typeface LabelFont = new("Segoe UI");

    private double[] _up = [], _down = [];

    public void SetData(double[] up, double[] down)
    {
        _up = up;
        _down = down;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;

        double mid = Math.Round(height / 2);
        dc.DrawLine(AxisPen, new Point(0, mid + 0.5), new Point(width, mid + 0.5));

        int count = _up.Length;
        if (count == 0) return;

        double upMax = Math.Max(MinimumScale, _up.Max());
        double downMax = Math.Max(MinimumScale, _down.Max());
        double step = width / count;
        double barWidth = Math.Max(1, step - 0.6);
        double half = mid - 1;

        for (int i = 0; i < count; i++)
        {
            double x = i * step;
            double upHeight = _up[i] / upMax * half;
            double downHeight = _down[i] / downMax * half;
            if (upHeight >= 0.5) dc.DrawRectangle(UploadBrush, null, new Rect(x, mid - upHeight, barWidth, upHeight));
            if (downHeight >= 0.5) dc.DrawRectangle(DownloadBrush, null, new Rect(x, mid + 1, barWidth, downHeight));
        }

        double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawText(Label(ByteFormat.Rate(upMax), dip), new Point(0, 0));
        FormattedText bottom = Label(ByteFormat.Rate(downMax), dip);
        dc.DrawText(bottom, new Point(0, height - bottom.Height));
    }

    private static FormattedText Label(string text, double pixelsPerDip) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, 9, LabelBrush, pixelsPerDip);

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

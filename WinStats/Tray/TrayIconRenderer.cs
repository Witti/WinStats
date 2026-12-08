using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using WinStats.Services;

namespace WinStats.Tray;

/// <summary>Draws the tray icon: either two lines of numbers or a small mirrored history chart.</summary>
internal static class TrayIconRenderer
{
    private static Color UploadColor => Views.Theme.Current.TraySecondary;
    private static Color DownloadColor => Views.Theme.Current.TrayPrimary;
    private const double ChartMinimumScale = 100 * 1024;

    /// <summary>Upload on the top line, download on the bottom line.</summary>
    public static Bitmap RenderText(int size, double uploadRate, double downloadRate)
    {
        var bitmap = new Bitmap(size, size);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float half = size / 2f;
        DrawFitted(g, ByteFormat.Compact(uploadRate), UploadColor, new RectangleF(0, 0, size, half));
        DrawFitted(g, ByteFormat.Compact(downloadRate), DownloadColor, new RectangleF(0, half, size, half));
        return bitmap;
    }

    private static void DrawFitted(Graphics g, string text, Color color, RectangleF box)
    {
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.Alignment = StringAlignment.Center;
        format.LineAlignment = StringAlignment.Center;

        // A condensed face keeps four characters readable in a 16-24 px icon.
        for (float px = box.Height * 1.25f; px >= 6; px -= 0.5f)
        {
            using var font = new Font("Bahnschrift Condensed", px, FontStyle.Regular, GraphicsUnit.Pixel);
            SizeF measured = g.MeasureString(text, font, int.MaxValue, StringFormat.GenericTypographic);
            if (measured.Width <= box.Width || px <= 6)
            {
                using var brush = new SolidBrush(color);
                g.DrawString(text, font, brush, box, format);
                return;
            }
        }
    }

    /// <summary>History with the newest sample at the right edge.</summary>
    public static Bitmap RenderChart(int size, double[] upHistory, double[] downHistory)
    {
        var bitmap = new Bitmap(size, size);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.None;

        int barWidth = size >= 24 ? 2 : 1;
        int columns = size / barWidth;
        int mid = size / 2;
        int start = Math.Max(0, upHistory.Length - columns);

        double upMax = ChartMinimumScale, downMax = ChartMinimumScale;
        for (int i = start; i < upHistory.Length; i++)
        {
            upMax = Math.Max(upMax, upHistory[i]);
            downMax = Math.Max(downMax, downHistory[i]);
        }

        using var upBrush = new SolidBrush(UploadColor);
        using var downBrush = new SolidBrush(DownloadColor);
        using var axis = new SolidBrush(Color.FromArgb(150, 160, 160, 165));
        g.FillRectangle(axis, 0, mid, size, 1);

        for (int i = start; i < upHistory.Length; i++)
        {
            int x = (i - start) * barWidth;
            int upHeight = (int)Math.Round(upHistory[i] / upMax * (mid - 1));
            int downHeight = (int)Math.Round(downHistory[i] / downMax * (size - mid - 2));
            if (upHeight > 0) g.FillRectangle(upBrush, x, mid - upHeight, barWidth, upHeight);
            if (downHeight > 0) g.FillRectangle(downBrush, x, mid + 1, barWidth, downHeight);
        }
        return bitmap;
    }
}

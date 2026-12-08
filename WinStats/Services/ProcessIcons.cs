using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WinStats.Services;

/// <summary>Program icons for process lists, looked up only for the rows that are shown and then cached.</summary>
public static class ProcessIcons
{
    private static readonly object Gate = new();
    private static readonly Dictionary<int, string?> PathByPid = new();
    private static readonly Dictionary<string, ImageSource?> IconByPath = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? ForPid(int pid)
    {
        lock (Gate)
        {
            if (!PathByPid.TryGetValue(pid, out string? path))
            {
                path = ImagePath(pid);
                PathByPid[pid] = path;
                if (PathByPid.Count > 2000) PathByPid.Clear(); // pids get reused; a rare reset is enough
            }
            return path is null ? null : ForPath(path);
        }
    }

    public static ImageSource? ForPath(string path)
    {
        lock (Gate)
        {
            if (IconByPath.TryGetValue(path, out ImageSource? cached)) return cached;

            ImageSource? image = null;
            try
            {
                using System.Drawing.Icon? icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon is not null)
                {
                    BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                        icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    source.Freeze();
                    image = source;
                }
            }
            catch
            {
                image = null;
            }
            IconByPath[path] = image;
            return image;
        }
    }

    /// <summary>Full path of the program; works without elevation for most processes.</summary>
    public static string? ImagePath(int pid)
    {
        if (pid is 0 or 4) return null;
        IntPtr handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            int size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}

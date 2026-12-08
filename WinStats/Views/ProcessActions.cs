using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>
/// The right-click menu of a row in a "top processes" list: open the program's folder or end it.
/// A row stands for all processes of one program (they are added up), so ending it ends all of them.
/// </summary>
internal static class ProcessActions
{
    private static string? _target;

    /// <summary>Fills the shared menu for the clicked row; rows without a program name get no menu.</summary>
    public static void OnOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement row || row.ContextMenu is not { } menu
            || row.DataContext?.GetType().GetProperty("Name")?.GetValue(row.DataContext) is not string name
            || string.IsNullOrWhiteSpace(name))
        {
            e.Handled = true;
            return;
        }

        _target = name;
        if (menu.Items.Count >= 2 && menu.Items[0] is MenuItem open && menu.Items[1] is MenuItem end)
        {
            open.Header = Loc.T("Process_OpenLocation");
            end.Header = Loc.F("Process_End", name);
        }
    }

    public static void OpenLocation()
    {
        if (_target is null) return;
        foreach (Process process in Process.GetProcessesByName(_target))
        {
            using (process)
            {
                if (ProcessIcons.ImagePath(process.Id) is not { } path) continue;
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false });
                }
                catch (Win32Exception)
                {
                    // Explorer could not be started; nothing to show.
                }
                return;
            }
        }
    }

    public static void End()
    {
        if (_target is null) return;
        foreach (Process process in Process.GetProcessesByName(_target))
        {
            using (process)
            {
                try
                {
                    process.Kill();
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // System processes and processes of other users cannot be ended from here.
                }
            }
        }
    }
}

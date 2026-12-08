using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>The install and uninstall dialog. The primary action runs while the dialog stays open, so errors can be shown in it.</summary>
public partial class SetupWindow : Window
{
    private readonly Func<bool, string?> _primaryAction;

    /// <param name="primaryAction">Gets the state of the option; returns null on success or an error text.</param>
    private SetupWindow(string title, string message, string option, bool optionChecked, string primary, string secondary,
        Func<bool, string?> primaryAction, string? note = null)
    {
        InitializeComponent();
        if (note is not null)
        {
            NoteText.Text = note;
            NoteText.Visibility = Visibility.Visible;
        }
        _primaryAction = primaryAction;
        TitleText.Text = title;
        MessageText.Text = message;
        Option.Content = option;
        Option.IsChecked = optionChecked;
        PrimaryButton.Content = primary;
        SecondaryButton.Content = secondary;
        Logo.Source = ProcessIcons.ForPath(AppInfo.ExePath);
    }

    /// <summary>True when the primary action was chosen and succeeded.</summary>
    public bool Done { get; private set; }

    public static SetupWindow ForInstall(Func<bool, string?> install) => new(
        Loc.T("Setup_InstallTitle"), Loc.T("Setup_InstallText"), Loc.T("Menu_Autostart"), true,
        Loc.T("Setup_Install"), Loc.T("Setup_RunOnce"), install, Loc.T("Setup_NetworkNote"));

    public static SetupWindow ForUninstall(Func<bool, string?> uninstall) => new(
        Loc.T("Setup_UninstallTitle"), Loc.T("Setup_UninstallText"), Loc.T("Setup_RemoveSettings"), false,
        Loc.T("Setup_Uninstall"), Loc.T("Common_Cancel"), uninstall);

    private void OnPrimary(object sender, RoutedEventArgs e)
    {
        PrimaryButton.IsEnabled = SecondaryButton.IsEnabled = false;
        string? error = _primaryAction(Option.IsChecked == true);
        if (error is null)
        {
            Done = true;
            Close();
            return;
        }
        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
        PrimaryButton.IsEnabled = SecondaryButton.IsEnabled = true;
    }

    private void OnSecondary(object sender, RoutedEventArgs e) => Close();

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    public void SavePng(string path)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render((Visual)Content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        encoder.Save(file);
    }
}

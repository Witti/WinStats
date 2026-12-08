using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinStats.Services;

namespace WinStats.Views;

/// <summary>
/// The app menu (right-click on the tray icon or the taskbar values): all settings as switches, chips
/// and segmented choices in one panel, in the same look as the module panels.
/// </summary>
public partial class MenuPanel : PopupWindow
{
    private readonly Settings _settings;
    private readonly List<RadioButton> _swatches = [];
    private bool _loading;

    public MenuPanel(Settings settings, bool isElevated)
    {
        _settings = settings;
        InitializeComponent();
        ElevateButton.Visibility = isElevated ? Visibility.Collapsed : Visibility.Visible;
        // A downloaded exe that was started without installing can still be installed from here.
        InstallButton.Visibility = AppInfo.IsInstalled || AppInfo.IsDevBuild ? Visibility.Collapsed : Visibility.Visible;
        UpdatesSwitch.Visibility = UpdateService.IsSupported ? Visibility.Visible : Visibility.Collapsed;
        UpdatesHint.Text = Loc.F("Menu_UpdatesHint", UpdateService.FeedHost);
        VersionText.Text = Loc.F("Menu_Version", AppInfo.Version);
        BuildSwatches();
        PageDisplay.IsChecked = true;
        Load();
    }

    /// <summary>Raised after a setting changed and was saved.</summary>
    public event Action? SettingsChanged;
    public event Action? ElevationRequested;
    public event Action? ExitRequested;
    public event Action? InstallRequested;

    /// <summary>The user clicked the update button for this release.</summary>
    public event Action<ReleaseInfo>? UpdateRequested;

    private ReleaseInfo? _update;

    /// <summary>Shows or hides the update button.</summary>
    public void SetUpdate(ReleaseInfo? release)
    {
        _update = release;
        UpdateButton.Visibility = release is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateButton.IsEnabled = true;
        if (release is not null) UpdateButton.Content = Loc.F("Update_Available", AppVersion.Parse(release.Tag)?.ToString(3) ?? release.Tag);
    }

    /// <summary>Replaces the update button's text while downloading; the button is locked meanwhile.</summary>
    public void SetUpdateStatus(string text, bool busy)
    {
        UpdateButton.Content = text;
        UpdateButton.IsEnabled = !busy;
    }

    /// <summary>
    /// Switching the Claude limits on or off edits Claude Code's settings file; if that fails,
    /// the switch falls back to what is really set.
    /// </summary>
    private void OnClaudeClicked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        if (ClaudeSwitch.IsChecked == true) ClaudeMonitor.Enable(_settings);
        else ClaudeMonitor.Disable(_settings);
        Load();
        SettingsChanged?.Invoke();
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (_update is not null) UpdateRequested?.Invoke(_update);
    }

    private void OnInstallClick(object sender, RoutedEventArgs e)
    {
        Hide();
        InstallRequested?.Invoke();
    }

    /// <summary>
    /// Autostart is applied right away, because the elevated variant can be declined at the administrator prompt;
    /// the switches then fall back to what is really set.
    /// </summary>
    private void OnAutostartClicked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        string mode = AutostartSwitch.IsChecked != true ? Autostart.Off
            : AutostartAdminSwitch.IsChecked == true ? Autostart.Elevated : Autostart.Normal;

        StayOpen = true; // the administrator prompt takes the focus away
        try
        {
            Autostart.Apply(_settings, mode, AppInfo.ExePath);
        }
        finally
        {
            StayOpen = false;
        }
        Load();
        Activate();
    }

    /// <summary>Opens the menu (or closes it when open) with the current settings.</summary>
    public void Open(int? anchorX)
    {
        if (!IsVisible) Load();
        Toggle(anchorX);
    }

    private void BuildSwatches()
    {
        var palettes = Theme.Palettes.Select(p => p.Id).Append(Theme.AccentPaletteId);
        foreach (string id in palettes)
        {
            Palette palette = Theme.PaletteFor(id);
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("PaletteSwatch"),
                GroupName = "Palette",
                Tag = id,
                ToolTip = palette.Name,
                Background = SwatchBrush(palette),
            };
            swatch.Checked += (_, _) =>
            {
                PaletteName.Text = palette.Name;
                if (_loading) return;
                _settings.Palette = id;
                Save();
            };
            swatch.MouseEnter += (_, _) => PaletteName.Text = palette.Name;
            swatch.MouseLeave += (_, _) => PaletteName.Text = Theme.PaletteFor(_settings.Palette).Name;
            _swatches.Add(swatch);
            Swatches.Children.Add(swatch);
        }
    }

    /// <summary>Diagonal split into the palette's two main colours.</summary>
    private static Brush SwatchBrush(Palette p)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        brush.GradientStops.Add(new GradientStop(p.Primary, 0));
        brush.GradientStops.Add(new GradientStop(p.Primary, 0.5));
        brush.GradientStops.Add(new GradientStop(p.Secondary, 0.5));
        brush.GradientStops.Add(new GradientStop(p.Secondary, 1));
        brush.Freeze();
        return brush;
    }

    private void Load()
    {
        _loading = true;
        try
        {
            ModeSystem.IsChecked = _settings.ThemeMode is not ("Dark" or "Light");
            ModeDark.IsChecked = _settings.ThemeMode == "Dark";
            ModeLight.IsChecked = _settings.ThemeMode == "Light";

            foreach (RadioButton swatch in _swatches) swatch.IsChecked = (string)swatch.Tag == _settings.Palette;
            if (_swatches.All(s => s.IsChecked != true)) _swatches[0].IsChecked = true;
            PaletteName.Text = Theme.PaletteFor(_settings.Palette).Name;

            ChipCpu.IsChecked = _settings.ShowCpuInTaskbar;
            ChipRam.IsChecked = _settings.ShowMemoryInTaskbar;
            ChipGpu.IsChecked = _settings.ShowGpuInTaskbar;
            ChipDisk.IsChecked = _settings.ShowDiskInTaskbar;
            ChipNetwork.IsChecked = _settings.ShowTaskbarWidget;
            ChipTemp.IsChecked = _settings.ShowTemperatureInTaskbar;
            ChipBattery.IsChecked = _settings.ShowBatteryInTaskbar;
            SizeSmall.IsChecked = _settings.TaskbarSize == "Small";
            SizeLarge.IsChecked = _settings.TaskbarSize == "Large";
            SizeMedium.IsChecked = _settings.TaskbarSize is not ("Small" or "Large");
            CompactSwitch.IsChecked = _settings.TaskbarCompact;
            NetworkFirstSwitch.IsChecked = _settings.TaskbarNetworkFirst;
            AlertsSwitch.IsChecked = _settings.ShowAlerts;
            OverlaySwitch.IsChecked = _settings.ShowOverlay;
            CornerBar.IsEnabled = _settings.ShowOverlay;
            CornerBar.Opacity = _settings.ShowOverlay ? 1 : 0.4;
            CornerTopRight.IsChecked = _settings.OverlayCorner == "TopRight";
            CornerBottomLeft.IsChecked = _settings.OverlayCorner == "BottomLeft";
            CornerBottomRight.IsChecked = _settings.OverlayCorner == "BottomRight";
            CornerTopLeft.IsChecked = _settings.OverlayCorner is not ("TopRight" or "BottomLeft" or "BottomRight");

            TrayText.IsChecked = _settings.TrayStyle != "Chart";
            TrayChart.IsChecked = _settings.TrayStyle == "Chart";

            LatencySwitch.IsChecked = _settings.MeasureLatency;
            PublicIpSwitch.IsChecked = _settings.ShowPublicIp;

            AutostartSwitch.IsChecked = _settings.Autostart != Autostart.Off;
            AutostartAdminSwitch.IsChecked = _settings.Autostart == Autostart.Elevated;
            AutostartAdminSwitch.IsEnabled = _settings.Autostart != Autostart.Off;
            UpdatesSwitch.IsChecked = _settings.CheckForUpdates;
            ClaudeSwitch.IsChecked = _settings.ShowClaudeLimits;
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnModeChecked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ThemeMode = sender == ModeDark ? "Dark" : sender == ModeLight ? "Light" : "System";
        Save();
    }

    private void OnSettingClicked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ShowCpuInTaskbar = ChipCpu.IsChecked == true;
        _settings.ShowMemoryInTaskbar = ChipRam.IsChecked == true;
        _settings.ShowGpuInTaskbar = ChipGpu.IsChecked == true;
        _settings.ShowDiskInTaskbar = ChipDisk.IsChecked == true;
        _settings.ShowTaskbarWidget = ChipNetwork.IsChecked == true;
        _settings.TrayStyle = TrayChart.IsChecked == true ? "Chart" : "Text";
        _settings.MeasureLatency = LatencySwitch.IsChecked == true;
        _settings.ShowPublicIp = PublicIpSwitch.IsChecked == true;
        _settings.CheckForUpdates = UpdatesSwitch.IsChecked == true;
        _settings.ShowTemperatureInTaskbar = ChipTemp.IsChecked == true;
        _settings.ShowBatteryInTaskbar = ChipBattery.IsChecked == true;
        _settings.TaskbarSize = SizeSmall.IsChecked == true ? "Small" : SizeLarge.IsChecked == true ? "Large" : "Medium";
        _settings.TaskbarCompact = CompactSwitch.IsChecked == true;
        _settings.TaskbarNetworkFirst = NetworkFirstSwitch.IsChecked == true;
        _settings.ShowAlerts = AlertsSwitch.IsChecked == true;
        _settings.ShowOverlay = OverlaySwitch.IsChecked == true;
        _settings.OverlayCorner = CornerTopRight.IsChecked == true ? "TopRight" : CornerBottomLeft.IsChecked == true ? "BottomLeft"
            : CornerBottomRight.IsChecked == true ? "BottomRight" : "TopLeft";
        CornerBar.IsEnabled = _settings.ShowOverlay;
        CornerBar.Opacity = _settings.ShowOverlay ? 1 : 0.4;
        Save();
    }

    private void Save()
    {
        _settings.Save();
        SettingsChanged?.Invoke();
    }

    protected override bool CanPin => false;

    private void OnPageChecked(object sender, RoutedEventArgs e)
    {
        if (DisplayPage is null || ModulesPage is null || GeneralPage is null) return; // still loading the XAML
        DisplayPage.Visibility = sender == PageDisplay ? Visibility.Visible : Visibility.Collapsed;
        ModulesPage.Visibility = sender == PageModules ? Visibility.Visible : Visibility.Collapsed;
        GeneralPage.Visibility = sender == PageGeneral ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Marks a palette as selected without saving it; used for snapshots taken with another palette.</summary>
    public void ShowSelectedPalette(string id)
    {
        _loading = true;
        foreach (RadioButton swatch in _swatches) swatch.IsChecked = (string)swatch.Tag == id;
        PaletteName.Text = Theme.PaletteFor(id).Name;
        _loading = false;
    }

    /// <summary>Shows one of the three pages (0-2); used for snapshots.</summary>
    public void ShowPage(int index)
    {
        (index == 1 ? PageModules : index == 2 ? PageGeneral : PageDisplay).IsChecked = true;
        UpdateLayout();
    }

    private void OnElevateClick(object sender, RoutedEventArgs e)
    {
        Hide();
        ElevationRequested?.Invoke();
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}

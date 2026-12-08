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
        BuildSwatches();
        Load();
    }

    /// <summary>Raised after a setting changed and was saved.</summary>
    public event Action? SettingsChanged;
    public event Action? ElevationRequested;
    public event Action? ExitRequested;

    /// <summary>Opens the menu (or closes it when open) with the current settings.</summary>
    public void Open(double? anchorX)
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

            TrayText.IsChecked = _settings.TrayStyle != "Chart";
            TrayChart.IsChecked = _settings.TrayStyle == "Chart";

            LatencySwitch.IsChecked = _settings.MeasureLatency;
            PublicIpSwitch.IsChecked = _settings.ShowPublicIp;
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
        Save();
    }

    private void Save()
    {
        _settings.Save();
        SettingsChanged?.Invoke();
    }

    private void OnElevateClick(object sender, RoutedEventArgs e)
    {
        Hide();
        ElevationRequested?.Invoke();
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}

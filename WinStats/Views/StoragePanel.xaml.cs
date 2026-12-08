using WinStats.Services;

namespace WinStats.Views;

public partial class StoragePanel : PopupWindow
{
    public StoragePanel()
    {
        InitializeComponent();
    }

    public void Update(StoragePanelState state, StorageSnapshot s, double[] read, double[] write)
    {
        DataContext = state;
        string systemLetter = state.SystemDrive.TrimEnd(':');
        VolumeInfo? system = s.Volumes.FirstOrDefault(v => v.Letter.Equals(systemLetter, StringComparison.OrdinalIgnoreCase))
                             ?? s.Volumes.FirstOrDefault();
        double used = system?.UsedFraction ?? 0;
        Gauge.SetData([new Segment(used, Theme.Current.Primary)], Fmt.Percent(used));
        // Same mirrored chart as the network panel: writes up (red), reads down (blue).
        Chart.SetData(write, read);
    }
}

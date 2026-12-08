using WinStats.Services;

namespace WinStats.Views;

public partial class CpuPanel : PopupWindow
{
    public CpuPanel()
    {
        InitializeComponent();
    }

    public void Update(CpuPanelState state, CpuSnapshot snapshot, double[] total, double[] system)
    {
        Theme t = Theme.Current;
        DataContext = state;
        Gauge.SetData([new Segment(snapshot.System, t.Secondary), new Segment(snapshot.User, t.Primary)], Fmt.Percent(snapshot.Total));
        Chart.TopBrush = t.Primary;
        Chart.BottomBrush = t.Secondary;
        Chart.SetData(total, system);
        Cores.SetData(snapshot.Cores
            .Select(c => (c.Usage, !snapshot.IsHybrid ? t.Primary : c.IsEfficiency ? t.Efficiency : t.Performance))
            .ToList());
    }
}

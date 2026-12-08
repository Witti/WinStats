using WinStats.Services;

namespace WinStats.Views;

public partial class MemoryPanel : PopupWindow
{
    public MemoryPanel()
    {
        InitializeComponent();
    }

    public void Update(MemoryPanelState state, MemorySnapshot s, double[] usedHistory)
    {
        Theme t = Theme.Current;
        DataContext = state;
        double total = Math.Max(1, s.Total);
        Gauge.SetData([new Segment(s.InUse / total, t.Primary)], Fmt.Percent(s.UsedFraction));
        Chart.TopBrush = t.Primary;
        Chart.SetData(usedHistory);
        Composition.SetData([
            new Segment(s.InUse / total, t.Primary),
            new Segment(s.Modified / total, t.Modified),
            new Segment(s.Standby / total, t.Standby),
        ]);
    }
}

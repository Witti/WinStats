using WinStats.Services;

namespace WinStats.Views;

public partial class GpuPanel : PopupWindow
{
    public GpuPanel()
    {
        InitializeComponent();
    }

    public void Update(GpuPanelState state, GpuSnapshot s, double[] usage)
    {
        Theme t = Theme.Current;
        DataContext = state;
        Gauge.SetData([new Segment(s.Usage, t.Efficiency)], Fmt.Percent(s.Usage));
        Chart.TopBrush = t.Efficiency;
        Chart.SetData(usage);
    }
}

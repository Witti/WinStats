using System.Windows;

namespace WinStats.Views;

public partial class NetworkPanel : PopupWindow
{
    public NetworkPanel()
    {
        InitializeComponent();
    }

    public event Action? ElevationRequested;

    public void Update(PanelState state, double[] upHistory, double[] downHistory)
    {
        DataContext = state;
        Chart.SetData(upHistory, downHistory);
        if (state.Traffic is { } traffic)
        {
            TrafficChart.TopBrush = Theme.Current.Primary;
            TrafficChart.ScaleLabel = traffic.ScaleLabel;
            TrafficChart.SetData(traffic.Days);
        }
    }

    private void OnProcessMenuOpening(object sender, System.Windows.Controls.ContextMenuEventArgs e) => ProcessActions.OnOpening(sender, e);

    private void OnElevateClick(object sender, RoutedEventArgs e) => ElevationRequested?.Invoke();
}

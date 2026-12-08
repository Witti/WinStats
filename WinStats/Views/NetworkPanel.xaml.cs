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
    }

    private void OnElevateClick(object sender, RoutedEventArgs e) => ElevationRequested?.Invoke();
}

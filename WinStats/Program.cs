using WinStats.Services;

namespace WinStats;

internal static class Program
{
    /// <summary>
    /// Entry point. The status line mode runs before any window framework is loaded:
    /// Claude Code starts it for every refresh of its status line, so it has to be quick.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains(ClaudeSettings.StatusLineArgument)) return ClaudeMonitor.RunStatusLine();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

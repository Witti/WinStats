using System.Windows;

namespace WinStats;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // "--snapshot <dir>" renders the panel and tray icons to PNG files and exits (used for checking the UI).
        // "--theme Dark|Light|System" and "--palette <id>" override the saved theme for this run.
        // "--lang en|de|fr|es" overrides the Windows display language for this run.
        string? snapshotDir = null, theme = null, palette = null, language = null;
        for (int i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i] == "--snapshot") snapshotDir = e.Args[i + 1];
            if (e.Args[i] == "--theme") theme = e.Args[i + 1];
            if (e.Args[i] == "--palette") palette = e.Args[i + 1];
            if (e.Args[i] == "--lang") language = e.Args[i + 1];
        }

        if (language is not null)
        {
            // Texts and number formats both follow the chosen language, on every thread.
            var culture = System.Globalization.CultureInfo.GetCultureInfo(language);
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = culture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;
            System.Globalization.CultureInfo.CurrentUICulture = culture;
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }

        if (snapshotDir is null)
        {
            _singleInstance = new Mutex(initiallyOwned: true, @"Local\WinStats.SingleInstance", out bool isFirst);
            if (!isFirst)
            {
                _singleInstance.Dispose();
                _singleInstance = null;
                Shutdown();
                return;
            }
        }

        _controller = new AppController(ReleaseSingleInstance);
        if (theme is not null || palette is not null) _controller.OverrideTheme(theme, palette);
        _controller.Start();
        if (snapshotDir is not null) _ = _controller.SnapshotAsync(snapshotDir);
    }

    private void ReleaseSingleInstance()
    {
        if (_singleInstance is null) return;
        _singleInstance.ReleaseMutex();
        _singleInstance.Dispose();
        _singleInstance = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        ReleaseSingleInstance();
        base.OnExit(e);
    }
}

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

        // "--install" and "--uninstall" (each with optional "--silent") set the app up or remove it, then exit.
        // "--uninstall --purge" also removes the settings.
        bool silent = e.Args.Contains("--silent");
        if (e.Args.Contains("--install") || e.Args.Contains("--uninstall"))
        {
            var setupSettings = Services.Settings.Load();
            Views.Theme.Apply(setupSettings.ThemeMode, setupSettings.Palette);
            int exitCode = e.Args.Contains("--uninstall")
                ? SetupFlow.Uninstall(setupSettings, silent, removeSettings: e.Args.Contains("--purge"))
                : SetupFlow.Install(setupSettings, silent);
            Shutdown(exitCode);
            return;
        }

        // A release exe started from somewhere else (e.g. the Downloads folder) offers to install itself once.
        if (snapshotDir is null && !Services.AppInfo.IsDevBuild && !Services.AppInfo.IsInstalled)
        {
            var firstRunSettings = Services.Settings.Load();
            if (!firstRunSettings.SkipInstallPrompt)
            {
                Views.Theme.Apply(firstRunSettings.ThemeMode, firstRunSettings.Palette);
                if (SetupFlow.OfferInstall(firstRunSettings))
                {
                    Shutdown();
                    return;
                }
                firstRunSettings.SkipInstallPrompt = true;
                firstRunSettings.Save();
            }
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
        // "--demo" shows sample data where the real one is personal; for screenshots that get published.
        _controller.Demo = e.Args.Contains("--demo");
        _controller.Start();
        if (snapshotDir is not null) _ = _controller.SnapshotAsync(snapshotDir);
    }

    // Handlers of the process menu and row template declared in App.xaml.
    private void OnProcessMenuOpening(object sender, System.Windows.Controls.ContextMenuEventArgs e) => Views.ProcessActions.OnOpening(sender, e);
    private void OnProcessOpenLocation(object sender, RoutedEventArgs e) => Views.ProcessActions.OpenLocation();
    private void OnProcessEnd(object sender, RoutedEventArgs e) => Views.ProcessActions.End();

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

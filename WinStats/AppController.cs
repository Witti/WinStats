using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WinStats.Services;
using WinStats.Tray;
using WinStats.Views;

namespace WinStats;

/// <summary>Owns the monitors, samples them once per second and feeds the panels, the tray icon and the taskbar widget.</summary>
public sealed class AppController : IDisposable
{
    private readonly Settings _settings = Settings.Load();
    private readonly NetworkMonitor _network = new();
    private readonly ProcessTrafficMonitor _traffic = new();
    private readonly LatencyMonitor _latency = new();
    private readonly PublicIpService _publicIp = new();
    private readonly CpuMonitor _cpu = new();
    private readonly MemoryMonitor _memory = new();
    private readonly ProcessUsage _processUsage = new();
    private readonly StorageMonitor _storage = new();
    private readonly GpuMonitor _gpu = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Action _releaseSingleInstance;
    private readonly NetworkPanel _networkPanel;
    private readonly CpuPanel _cpuPanel;
    private readonly MemoryPanel _memoryPanel;
    private readonly StoragePanel _storagePanel;
    private readonly GpuPanel _gpuPanel;
    private readonly ClaudePanel _claudePanel;
    private readonly ClaudeMonitor _claude = new();
    private ClaudeLimits? _claudeSample; // snapshots show sample limits instead of the user's
    private readonly UpdateService _updates = new();
    private readonly MenuPanel _menu;
    private readonly TrayIcon _tray;
    private readonly TaskbarWidget _widget;

    public AppController(Action releaseSingleInstance)
    {
        _releaseSingleInstance = releaseSingleInstance;
        _latency.Enabled = _settings.MeasureLatency;
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        _networkPanel = new NetworkPanel();
        _networkPanel.ElevationRequested += RestartElevated;
        _cpuPanel = new CpuPanel();
        _memoryPanel = new MemoryPanel();
        _storagePanel = new StoragePanel();
        _gpuPanel = new GpuPanel();
        _claudePanel = new ClaudePanel();

        _menu = new MenuPanel(_settings, _traffic.IsAvailable);
        _menu.ElevationRequested += RestartElevated;
        _menu.ExitRequested += () => Application.Current.Shutdown();
        _menu.SettingsChanged += () =>
        {
            _latency.Enabled = _settings.MeasureLatency;
            if (!_settings.ShowPublicIp) _publicIp.Clear();
            ApplyTheme();
            // Switching update checks on looks right away instead of waiting for the daily check.
            if (_settings.CheckForUpdates && UpdateService.IsSupported && _updates.Available is null) _ = _updates.CheckAsync();
            if (!_settings.CheckForUpdates) _menu!.SetUpdate(null);
        };
        _menu.InstallRequested += () =>
        {
            if (SetupFlow.OfferInstall(_settings, beforeLaunch: _releaseSingleInstance)) Application.Current.Shutdown();
        };
        _menu.UpdateRequested += release => _ = InstallUpdateAsync(release);
        _updates.Changed += () => _dispatcher.BeginInvoke(() => _menu.SetUpdate(_settings.CheckForUpdates ? _updates.Available : null));

        // Keeps the autostart entry pointing at this exe after a reinstall or move.
        if (!AppInfo.IsDevBuild) Autostart.Refresh(_settings, AppInfo.ExePath);
        // Same for the status line entry in Claude Code's settings.
        if (!AppInfo.IsDevBuild && _settings.ShowClaudeLimits) ClaudeMonitor.Enable(_settings);

        _tray = new TrayIcon(_settings);
        _tray.Clicked += () => _networkPanel.Toggle();
        _tray.MenuRequested += () => _menu.Open(CursorX());

        _widget = new TaskbarWidget();
        _widget.Clicked += (module, anchorX) => PanelFor(module).Toggle(anchorX);
        _widget.MenuRequested += () => _menu.Open(CursorX());
    }

    /// <summary>
    /// Downloads and starts the new version's installer, then quits so it can replace this one.
    /// Without an installer to download (or when not installed), the release page is opened instead.
    /// </summary>
    private async Task InstallUpdateAsync(ReleaseInfo release)
    {
        _menu.StayOpen = true;
        var progress = new Progress<double>(p => _menu.SetUpdateStatus(Loc.F("Update_Downloading", Fmt.Percent(p)), busy: true));
        _menu.SetUpdateStatus(Loc.F("Update_Downloading", ""), busy: true);

        bool started = await _updates.DownloadAndStartAsync(release, progress);
        _menu.StayOpen = false;
        if (started)
        {
            _releaseSingleInstance();
            Application.Current.Shutdown();
            return;
        }

        if (release.PageUrl.Length > 0)
        {
            _menu.SetUpdateStatus(Loc.T("Update_Failed"), busy: false);
            try
            {
                Process.Start(new ProcessStartInfo(release.PageUrl) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                // no browser to open it with
            }
        }
        await Task.Delay(TimeSpan.FromSeconds(4));
        _menu.SetUpdate(release);
    }

    /// <summary>Mouse position on screen in device-independent units, to open the menu where the click was.</summary>
    private static double CursorX() =>
        System.Windows.Forms.Cursor.Position.X / (GetDpiForSystem() / 96.0);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    private string? _themeModeOverride, _paletteOverride;

    /// <summary>Uses a theme for this run only, without saving it (for snapshots).</summary>
    public void OverrideTheme(string? mode, string? palette)
    {
        _themeModeOverride = mode;
        _paletteOverride = palette;
        ApplyTheme();
    }

    private void ApplyTheme() =>
        Theme.Apply(_themeModeOverride ?? _settings.ThemeMode, _paletteOverride ?? _settings.Palette);

    /// <summary>Windows switched between light and dark, or changed the accent colour.</summary>
    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
        {
            _dispatcher.BeginInvoke(ApplyTheme);
        }
    }

    private PopupWindow PanelFor(Module module) => module switch
    {
        Module.Cpu => _cpuPanel,
        Module.Memory => _memoryPanel,
        Module.Gpu => _gpuPanel,
        Module.Claude => _claudePanel,
        Module.Storage => _storagePanel,
        _ => _networkPanel,
    };

    public void Start()
    {
        _traffic.Start();
        _ = Task.Run(() => _latency.RunAsync(_stop.Token));
        _ = Task.Run(SampleLoopAsync);
        _ = Task.Run(() => _updates.RunAsync(() => _settings.CheckForUpdates, _stop.Token));
    }

    private async Task SampleLoopAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do
            {
                try
                {
                    Tick();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One failing sample must not stop the loop; the next second tries again.
                    Log(ex);
                }
            }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    /// <summary>One sample of every module, off the UI thread; the UI is updated in one dispatcher call.</summary>
    private void Tick()
    {
        // Network
        NetworkSnapshot net = _network.Sample();
        IReadOnlyList<ProcessTraffic> traffic = _traffic.Sample();
        bool showPublicIp = _settings.ShowPublicIp;
        if (showPublicIp && net.IsOnline) _publicIp.RefreshIfStale(net.InterfaceId);
        PanelState netState = PanelState.From(
            net, _latency.Current, _settings.MeasureLatency, showPublicIp, _publicIp.Value, _traffic.IsAvailable, traffic);
        var (up, down) = _network.GetHistory();

        // CPU and RAM share one read of the process table.
        List<ProcessEntry> processes = SystemProcesses.Read();
        CpuSnapshot cpu = _cpu.Sample(processes);
        MemorySnapshot memory = _memory.Sample(processes);
        StorageSnapshot storage = _storage.Sample();
        GpuSnapshot gpu = _gpu.Sample(processes);

        bool cpuOpen = false, memoryOpen = false, storageOpen = false;
        _dispatcher.Invoke(() =>
        {
            cpuOpen = _cpuPanel.IsVisible;
            memoryOpen = _memoryPanel.IsVisible;
            storageOpen = _storagePanel.IsVisible;
        });
        // Process lists are only built for open panels; rate-based ones still run to keep their baseline.
        IReadOnlyList<ProcessValue> topCpu = _processUsage.TopCpu(processes);
        IReadOnlyList<ProcessValue> topIo = _processUsage.TopIo(processes);
        CpuPanelState cpuState = CpuPanelState.From(_cpu, cpu, cpuOpen ? topCpu : []);
        MemoryPanelState memoryState = MemoryPanelState.From(
            _memory, memory, memoryOpen ? ProcessUsage.TopMemory(processes) : []);
        StoragePanelState storageState = StoragePanelState.From(
            storage, storageOpen ? topIo : [], Theme.Current.Primary, Theme.Current.Warning, Theme.Current.Critical);
        GpuPanelState gpuState = GpuPanelState.From(_gpu, gpu);
        double[] cpuTotal = _cpu.TotalHistory.ToArray(), cpuSystem = _cpu.SystemHistory.ToArray();
        double[] memoryUsed = _memory.UsedHistory.ToArray();
        double[] diskRead = _storage.ReadHistory.ToArray(), diskWrite = _storage.WriteHistory.ToArray();
        double[] gpuUsage = _gpu.UsageHistory.ToArray();

        bool showClaude = _settings.ShowClaudeLimits || _claudeSample is not null;
        DateTimeOffset now = DateTimeOffset.Now;
        ClaudeLimits? claude = showClaude ? _claudeSample ?? _claude.Read() : null;
        ClaudeLimits? claudeNow = claude?.At(now);
        ClaudePanelState claudeState = ClaudePanelState.From(claude, now);

        var taskbar = new TaskbarValues(
            _settings.ShowCpuInTaskbar ? cpu.Total : null,
            _settings.ShowMemoryInTaskbar ? memory.UsedFraction : null,
            _settings.ShowGpuInTaskbar && _gpu.Adapter is not null ? gpu.Usage : null,
            _settings.ShowDiskInTaskbar ? storage.MaxActive : null,
            _settings.ShowTaskbarWidget, net.UploadRate, net.DownloadRate,
            // NaN: the line is shown without a value until Claude Code has reported.
            showClaude ? claudeNow?.FiveHour?.UsedPercent / 100 ?? double.NaN : null,
            showClaude ? claudeNow?.Week?.UsedPercent / 100 ?? double.NaN : null);

        _ = _dispatcher.BeginInvoke(() =>
        {
            _networkPanel.Update(netState, up, down);
            _cpuPanel.Update(cpuState, cpu, cpuTotal, cpuSystem);
            _memoryPanel.Update(memoryState, memory, memoryUsed);
            _storagePanel.Update(storageState, storage, diskRead, diskWrite);
            _gpuPanel.Update(gpuState, gpu, gpuUsage);
            _claudePanel.Update(claudeState);
            _tray.Update(net.UploadRate, net.DownloadRate, up, down);
            _widget.Update(taskbar);
        });
    }

    private string? _lastLogged;

    /// <summary>Writes errors to %APPDATA%\WinStats\error.log, each distinct one only once per run.</summary>
    private void Log(Exception ex)
    {
        string text = ex.ToString();
        if (text == _lastLogged) return;
        _lastLogged = text;
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinStats");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"), $"{DateTime.Now:O}\n{text}\n\n");
        }
        catch (IOException)
        {
            // Nowhere to report it; carry on.
        }
    }

    private void RestartElevated()
    {
        string? exe = Environment.ProcessPath;
        if (exe is null) return;

        _releaseSingleInstance();
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (Win32Exception)
        {
            // The user declined the UAC prompt: keep running unelevated.
        }
    }

    /// <summary>Lets the monitors collect a few samples, writes the panels and icons as PNG files, then exits.</summary>
    public async Task SnapshotAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        // Sample limits: one window in the warning range, one low, reported a few minutes ago.
        _claudeSample = new ClaudeLimits(new ClaudeWindow(78, DateTimeOffset.Now.AddHours(2.2)), new ClaudeWindow(31, DateTimeOffset.Now.AddDays(3.4)), DateTimeOffset.Now.AddMinutes(-4), "Opus");
        PopupWindow[] panels = [_networkPanel, _cpuPanel, _memoryPanel, _storagePanel, _gpuPanel, _claudePanel, _menu];
        foreach (PopupWindow panel in panels)
        {
            panel.StayOpen = true;
            panel.Show();
        }
        await Task.Delay(TimeSpan.FromSeconds(9));
        _networkPanel.SavePng(Path.Combine(directory, "panel.png"));
        _cpuPanel.SavePng(Path.Combine(directory, "panel-cpu.png"));
        _memoryPanel.SavePng(Path.Combine(directory, "panel-ram.png"));
        _storagePanel.SavePng(Path.Combine(directory, "panel-storage.png"));
        _gpuPanel.SavePng(Path.Combine(directory, "panel-gpu.png"));
        _claudePanel.SavePng(Path.Combine(directory, "panel-claude.png"));
        _menu.SetUpdate(new ReleaseInfo("v9.9.9", "", null)); // sample, to see the update button
        await Task.Delay(300);
        _menu.SavePng(Path.Combine(directory, "menu.png"));
        foreach (var (dialog, name) in new[]
                 {
                     (SetupWindow.ForInstall(_ => null), "setup-install.png"),
                     (SetupWindow.ForUninstall(_ => null), "setup-uninstall.png"),
                 })
        {
            dialog.Show();
            await Task.Delay(300);
            dialog.SavePng(Path.Combine(directory, name));
            dialog.Close();
        }

        var (up, down) = _network.GetHistory();
        foreach (int size in new[] { 16, 24, 32 })
        {
            using var text = TrayIconRenderer.RenderText(size, up[^1], down[^1]);
            text.Save(Path.Combine(directory, $"tray-text-{size}.png"));
            using var chart = TrayIconRenderer.RenderChart(size, up, down);
            chart.Save(Path.Combine(directory, $"tray-chart-{size}.png"));
        }
        // Widest realistic values, to check nothing gets cut off; 82 % shows the warning colour.
        var sample = new TaskbarValues(0.82, 0.47, 0.96, 0.03, true, 999 * 1024, 88.8 * 1024 * 1024, 0.78, 0.31);
        _widget.SavePreview(Path.Combine(directory, "taskbar-widget.png"), sample, lightTaskbar: false);
        _widget.SavePreview(Path.Combine(directory, "taskbar-widget-light.png"), sample, lightTaskbar: true);
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _stop.Cancel();
        _traffic.Dispose();
        _tray.Dispose();
    }
}

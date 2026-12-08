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

/// <summary>
/// Owns the monitors, samples them once per second and feeds the panels, the tray icon, the taskbar values
/// (one widget per taskbar), the full-screen overlay and the notifications.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly Settings _settings = Settings.Load();
    private readonly NetworkMonitor _network = new();
    private readonly ProcessTrafficMonitor _traffic = new();
    private readonly TrafficHistory _history = new();
    private readonly LatencyMonitor _latency = new();
    private readonly PublicIpService _publicIp = new();
    private readonly CpuMonitor _cpu = new();
    private readonly MemoryMonitor _memory = new();
    private readonly ProcessUsage _processUsage = new();
    private readonly StorageMonitor _storage = new();
    private readonly GpuMonitor _gpu = new();
    private readonly SensorMonitor _sensors;
    private readonly BatteryMonitor _battery = new();
    private readonly ClaudeMonitor _claude = new();
    private readonly UpdateService _updates = new();
    private readonly AlertTracker _alerts = new(cooldown: TimeSpan.FromMinutes(10));
    private readonly CancellationTokenSource _stop = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Action _releaseSingleInstance;

    private readonly NetworkPanel _networkPanel;
    private readonly CpuPanel _cpuPanel;
    private readonly MemoryPanel _memoryPanel;
    private readonly StoragePanel _storagePanel;
    private readonly GpuPanel _gpuPanel;
    private readonly ClaudePanel _claudePanel;
    private readonly SensorsPanel _sensorsPanel;
    private readonly BatteryPanel _batteryPanel;
    private readonly PopupWindow[] _panels;
    private readonly MenuPanel _menu;
    private readonly TrayIcon _tray;
    private readonly Dictionary<IntPtr, TaskbarWidget> _widgets = new();
    private readonly OverlayWindow _overlay = new();

    private ClaudeLimits? _claudeSample; // snapshots show sample limits instead of the user's
    private bool _snapshotMode;

    /// <summary>Replaces personal details by sample data, for screenshots that get published (see DemoData).</summary>
    public bool Demo { get; set; }
    private long _tick;

    public AppController(Action releaseSingleInstance)
    {
        _releaseSingleInstance = releaseSingleInstance;
        _latency.Enabled = _settings.MeasureLatency;
        _sensors = new SensorMonitor(isElevated: _traffic.IsAvailable);
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        _networkPanel = new NetworkPanel();
        _networkPanel.ElevationRequested += RestartElevated;
        _cpuPanel = new CpuPanel();
        _memoryPanel = new MemoryPanel();
        _storagePanel = new StoragePanel();
        _gpuPanel = new GpuPanel();
        _claudePanel = new ClaudePanel();
        _sensorsPanel = new SensorsPanel();
        _batteryPanel = new BatteryPanel();
        _panels = [_networkPanel, _cpuPanel, _memoryPanel, _storagePanel, _gpuPanel, _claudePanel, _sensorsPanel, _batteryPanel];
        foreach (PopupWindow panel in _panels) panel.PinChanged += RememberPin;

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
        _tray.MenuRequested += () => _menu.Open(Desktop.Cursor().X);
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
        Module.Sensors => _sensorsPanel,
        Module.Battery => _batteryPanel,
        _ => _networkPanel,
    };

    /// <summary>Remembers where a panel is pinned, or forgets it when it was unpinned.</summary>
    private void RememberPin(PopupWindow panel)
    {
        if (_snapshotMode) return;
        string name = panel.GetType().Name;
        if (panel.IsPinned) _settings.PinnedPanels[name] = [panel.Left, panel.Top];
        else _settings.PinnedPanels.Remove(name);
        _settings.Save();
    }

    public void Start()
    {
        foreach (PopupWindow panel in _panels)
        {
            if (_settings.PinnedPanels.TryGetValue(panel.GetType().Name, out double[]? place) && place.Length == 2)
            {
                panel.RestorePinned(place[0], place[1]);
            }
        }

        _traffic.Start();
        _ = Task.Run(() => _latency.RunAsync(_stop.Token));
        _ = Task.Run(() => _battery.RunAsync(_stop.Token));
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
        _tick++;
        DateTimeOffset now = DateTimeOffset.Now;

        // About a third of the memory is only touched while starting (loading libraries, building the windows).
        // Handing those pages back once, after startup has settled, lowers what the app occupies from then on;
        // measured: about 190 MB before, about 120 MB after, and it stays there.
        if (_tick == 30 && !_snapshotMode) EmptyWorkingSet(Process.GetCurrentProcess().Handle);

        bool networkOpen = false, cpuOpen = false, memoryOpen = false, storageOpen = false, sensorsOpen = false;
        _dispatcher.Invoke(() =>
        {
            networkOpen = _networkPanel.IsVisible;
            cpuOpen = _cpuPanel.IsVisible;
            memoryOpen = _memoryPanel.IsVisible;
            storageOpen = _storagePanel.IsVisible;
            sensorsOpen = _sensorsPanel.IsVisible;
        });

        // Network
        NetworkSnapshot net = _network.Sample();
        IReadOnlyList<ProcessTraffic> traffic = _traffic.Sample();
        _history.Record(net, _traffic.LastBytesByProgram);
        bool showPublicIp = _settings.ShowPublicIp;
        if (showPublicIp && net.IsOnline) _publicIp.RefreshIfStale(net.InterfaceId);
        PanelState netState = PanelState.From(
            net, _latency.Current, _settings.MeasureLatency, showPublicIp, _publicIp.Value, _traffic.IsAvailable, traffic);
        // The history sums are only worked out while someone looks at them.
        if (networkOpen) netState = netState with { Traffic = TrafficState.From(_history.Ledger, DateOnly.FromDateTime(now.DateTime)) };
        var (up, down) = _network.GetHistory();

        // CPU, RAM and GPU share one read of the process table.
        List<ProcessEntry> processes = SystemProcesses.Read();
        CpuSnapshot cpu = _cpu.Sample(processes);
        MemorySnapshot memory = _memory.Sample(processes);
        StorageSnapshot storage = _storage.Sample();
        GpuSnapshot gpu = _gpu.Sample(processes);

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

        // Sensors are read every two seconds, and only while their panel is open.
        if (sensorsOpen && _tick % 2 == 0) _sensors.Refresh();
        SensorSnapshot sensors = _sensors.Latest;
        SensorsPanelState sensorsState = SensorsPanelState.From(sensors);
        double? temperature = HottestTemperature(gpu, sensors);

        BatterySnapshot battery = _battery.Latest;
        BatteryPanelState batteryState = BatteryPanelState.From(battery);

        bool showClaude = _settings.ShowClaudeLimits || _claudeSample is not null;
        ClaudeLimits? claude = showClaude ? _claudeSample ?? _claude.Read() : null;
        ClaudeLimits? claudeNow = claude?.At(now);
        ClaudePanelState claudeState = ClaudePanelState.From(claude, now);

        var content = new TaskbarContent(
            TaskbarItems(cpu, memory, gpu, storage, temperature, battery, showClaude, claudeNow),
            _settings.ShowTaskbarWidget, net.UploadRate, net.DownloadRate);
        var layout = new TaskbarLayout(_settings.TaskbarSize, _settings.TaskbarCompact, _settings.TaskbarNetworkFirst);
        if (Demo)
        {
            netState = DemoData.Network(netState);
            cpuState = DemoData.Cpu(cpuState);
            memoryState = DemoData.Memory(memoryState);
            storageState = DemoData.Storage(storageState);
            gpuState = DemoData.Gpu(gpuState);
            batteryState = DemoData.Battery(batteryState);
        }

        List<IntPtr> taskbars = Desktop.Taskbars();
        IntPtr fullscreen = Desktop.FullscreenMonitor();
        string overlayText = OverlayText(cpu, memory, gpu);

        List<(string Title, string Text, bool Warning)> notifications =
            _snapshotMode || !_settings.ShowAlerts ? [] : CheckAlerts(now, net, memory, storage, gpu, battery, claudeNow);

        _ = _dispatcher.BeginInvoke(() =>
        {
            _networkPanel.Update(netState, up, down);
            _cpuPanel.Update(cpuState, cpu, cpuTotal, cpuSystem);
            _memoryPanel.Update(memoryState, memory, memoryUsed);
            _storagePanel.Update(storageState, storage, diskRead, diskWrite);
            _gpuPanel.Update(gpuState, gpu, gpuUsage);
            _claudePanel.Update(claudeState);
            _sensorsPanel.Update(sensorsState);
            _batteryPanel.Update(batteryState, battery);
            _tray.Update(net.UploadRate, net.DownloadRate, up, down);

            SyncWidgets(taskbars);
            foreach (TaskbarWidget widget in _widgets.Values) widget.Update(content, layout, fullscreen);

            if (_settings.ShowOverlay && fullscreen != IntPtr.Zero) _overlay.ShowOn(fullscreen, _settings.OverlayCorner, overlayText);
            else if (_overlay.IsVisible) _overlay.Hide();

            foreach (var (title, text, warning) in notifications) _tray.Notify(title, text, warning);
        });
    }

    /// <summary>The values for the taskbar, in display order; which ones appear is set in the menu.</summary>
    private List<TaskbarItem> TaskbarItems(CpuSnapshot cpu, MemorySnapshot memory, GpuSnapshot gpu, StorageSnapshot storage,
        double? temperature, BatterySnapshot battery, bool showClaude, ClaudeLimits? claude)
    {
        var items = new List<TaskbarItem>();
        void Load(Module module, string label, double fraction) =>
            items.Add(new TaskbarItem(module, label, Fmt.Percent(fraction), Readings.LoadLevel(fraction)));

        if (_settings.ShowCpuInTaskbar) Load(Module.Cpu, "CPU", cpu.Total);
        if (_settings.ShowMemoryInTaskbar) Load(Module.Memory, "RAM", memory.UsedFraction);
        if (_settings.ShowGpuInTaskbar && _gpu.Adapter is not null) Load(Module.Gpu, "GPU", gpu.Usage);
        if (_settings.ShowDiskInTaskbar) Load(Module.Storage, "SSD", storage.MaxActive);
        if (_settings.ShowTemperatureInTaskbar)
        {
            items.Add(temperature is { } t
                ? new TaskbarItem(Module.Sensors, "TMP", $"{t:0} °C", t >= 90 ? 2 : t >= 80 ? 1 : 0)
                : new TaskbarItem(Module.Sensors, "TMP", "–"));
        }
        if (_settings.ShowBatteryInTaskbar)
        {
            items.Add(battery.LowestCharge is { } charge
                ? new TaskbarItem(Module.Battery, "BAT", Fmt.Percent(charge), BatteryPanelState.Level(charge))
                : new TaskbarItem(Module.Battery, "BAT", "–"));
        }
        if (showClaude)
        {
            // "–" until Claude Code has reported for the first time.
            foreach (var (label, window) in new[] { ("5h", claude?.FiveHour), ("7d", claude?.Week) })
            {
                items.Add(window is null
                    ? new TaskbarItem(Module.Claude, label, "–")
                    : new TaskbarItem(Module.Claude, label, Fmt.Percent(window.UsedPercent / 100), Readings.LoadLevel(window.UsedPercent / 100)));
            }
        }
        return items;
    }

    /// <summary>The hottest of the graphics card and, once the sensor library is loaded, the CPU.</summary>
    private static double? HottestTemperature(GpuSnapshot gpu, SensorSnapshot sensors)
    {
        double? hottest = gpu.Sensors.TemperatureC;
        foreach (SensorGroup group in sensors.Groups)
        {
            foreach (SensorReading reading in group.Readings)
            {
                if (reading.Kind == SensorKind.Temperature && (hottest is null || reading.Value > hottest)) hottest = reading.Value;
            }
        }
        return hottest;
    }

    private string OverlayText(CpuSnapshot cpu, MemorySnapshot memory, GpuSnapshot gpu)
    {
        var parts = new List<string>();
        if (_gpu.Adapter is not null)
        {
            string temperature = gpu.Sensors.TemperatureC is { } t ? $"  {t:0} °C" : "";
            parts.Add($"GPU {Fmt.Percent(gpu.Usage)}{temperature}");
        }
        parts.Add($"CPU {Fmt.Percent(cpu.Total)}");
        parts.Add($"RAM {Fmt.Percent(memory.UsedFraction)}");
        if (_settings.MeasureLatency && _latency.Current.LatencyMs is { } ping) parts.Add($"Ping {ping:0} ms");
        return string.Join("     ", parts);
    }

    /// <summary>
    /// Looks for conditions worth a notification. Each one must last a moment before it is reported, is reported
    /// once, and then stays quiet for ten minutes (see <see cref="AlertTracker"/>).
    /// </summary>
    private List<(string, string, bool)> CheckAlerts(DateTimeOffset now, NetworkSnapshot net, MemorySnapshot memory,
        StorageSnapshot storage, GpuSnapshot gpu, BatterySnapshot battery, ClaudeLimits? claude)
    {
        var result = new List<(string, string, bool)>();
        void Check(string key, bool active, double holdSeconds, Func<(string Title, string Text)> message)
        {
            if (_alerts.Evaluate(key, active, TimeSpan.FromSeconds(holdSeconds), now) != AlertChange.Raised) return;
            var (title, text) = message();
            result.Add((title, text, true));
        }

        double gpuTemperature = gpu.Sensors.TemperatureC ?? 0;
        Check("gpu-hot", gpuTemperature >= _settings.GpuTemperatureAlert, 10,
            () => (Loc.T("Alert_GpuHot"), Loc.F("Alert_GpuHotText", $"{gpuTemperature:0}")));

        foreach (VolumeInfo volume in storage.Volumes)
        {
            Check($"drive-full:{volume.Letter}", volume.UsedFraction * 100 >= _settings.DriveFullAlert, 0,
                () => (Loc.F("Alert_DriveFull", $"{volume.Letter}:"), Loc.F("Alert_DriveFullText", ByteFormat.Size(volume.Free))));
        }

        Check("memory-full", memory.UsedFraction >= 0.95, 30,
            () => (Loc.T("Alert_MemoryFull"), Loc.F("Alert_MemoryFullText", ByteFormat.Size(memory.InUse))));

        // The connection gets a notification both when it is lost and when it is back.
        switch (_alerts.Evaluate("offline", !net.IsOnline, TimeSpan.FromSeconds(5), now))
        {
            case AlertChange.Raised: result.Add((Loc.T("Alert_Offline"), Loc.T("Alert_OfflineText"), true)); break;
            case AlertChange.Cleared: result.Add((Loc.T("Alert_Online"), Loc.T("Alert_OnlineText"), false)); break;
        }

        if (battery.System is { } own)
        {
            Check("battery-low", own.Charge <= 0.10 && !own.PluggedIn, 0, () => (Loc.T("Alert_BatteryLow"), Fmt.Percent(own.Charge)));
        }
        foreach (DeviceBattery device in battery.Devices)
        {
            Check($"battery-low:{device.Name}", device.Charge <= 0.10, 0,
                () => (Loc.T("Alert_BatteryLow"), $"{device.Name}: {Fmt.Percent(device.Charge)}"));
        }

        if (claude?.FiveHour is { } session)
        {
            Check("claude-session", session.UsedPercent >= 90, 0,
                () => (Loc.T("Alert_ClaudeLimit"), $"{Loc.T("Claude_Session")}: {Fmt.Percent(session.UsedPercent / 100)}"));
        }
        if (claude?.Week is { } week)
        {
            Check("claude-week", week.UsedPercent >= 90, 0,
                () => (Loc.T("Alert_ClaudeLimit"), $"{Loc.T("Claude_Week")}: {Fmt.Percent(week.UsedPercent / 100)}"));
        }
        return result;
    }

    /// <summary>Keeps one widget per taskbar: new monitors get one, removed monitors lose theirs. UI thread only.</summary>
    private void SyncWidgets(List<IntPtr> taskbars)
    {
        foreach (IntPtr gone in _widgets.Keys.Where(t => !taskbars.Contains(t)).ToList())
        {
            _widgets[gone].Close();
            _widgets.Remove(gone);
        }
        foreach (IntPtr taskbar in taskbars)
        {
            if (_widgets.ContainsKey(taskbar)) continue;
            var widget = new TaskbarWidget(taskbar);
            widget.Clicked += (module, anchorX) => PanelFor(module).Toggle(anchorX);
            widget.MenuRequested += () => _menu.Open(Desktop.Cursor().X);
            _widgets[taskbar] = widget;
        }
    }

    [System.Runtime.InteropServices.DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr process);

    private string? _lastLogged;

    /// <summary>Writes errors to %APPDATA%\WinStats\error.log, each distinct one only once per run.</summary>
    private void Log(Exception ex)
    {
        string text = ex.ToString();
        if (text == _lastLogged) return;
        _lastLogged = text;
        try
        {
            Directory.CreateDirectory(AppInfo.SettingsDir);
            File.AppendAllText(Path.Combine(AppInfo.SettingsDir, "error.log"), $"{DateTime.Now:O}\n{text}\n\n");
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
        _snapshotMode = true;
        Directory.CreateDirectory(directory);
        // Sample limits: one window in the warning range, one low, reported a few minutes ago.
        _claudeSample = new ClaudeLimits(new ClaudeWindow(78, DateTimeOffset.Now.AddHours(2.2)), new ClaudeWindow(31, DateTimeOffset.Now.AddDays(3.4)), DateTimeOffset.Now.AddMinutes(-4), "Opus");
        foreach (PopupWindow panel in _panels.Append(_menu))
        {
            panel.StayOpen = true;
            panel.Show();
        }
        await Task.Delay(TimeSpan.FromSeconds(9));

        (PopupWindow Panel, string Name)[] files =
        [
            (_networkPanel, "panel.png"), (_cpuPanel, "panel-cpu.png"), (_memoryPanel, "panel-ram.png"),
            (_storagePanel, "panel-storage.png"), (_gpuPanel, "panel-gpu.png"), (_claudePanel, "panel-claude.png"),
            (_sensorsPanel, "panel-sensors.png"), (_batteryPanel, "panel-battery.png"),
        ];
        foreach (var (panel, name) in files) panel.SavePng(Path.Combine(directory, name));

        // A sample release, to see the update button; published screenshots show the menu as it normally is.
        if (!Demo) _menu.SetUpdate(new ReleaseInfo("v9.9.9", "", null));
        if (_paletteOverride is not null) _menu.ShowSelectedPalette(_paletteOverride);
        for (int page = 0; page < 3; page++)
        {
            _menu.ShowPage(page);
            await Task.Delay(300);
            _menu.SavePng(Path.Combine(directory, $"menu-{page + 1}.png"));
        }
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
        var sample = new TaskbarContent(
        [
            new TaskbarItem(Module.Cpu, "CPU", Fmt.Percent(0.82), 1), new TaskbarItem(Module.Memory, "RAM", Fmt.Percent(0.47)),
            new TaskbarItem(Module.Gpu, "GPU", Fmt.Percent(0.96), 2), new TaskbarItem(Module.Storage, "SSD", Fmt.Percent(0.03)),
            new TaskbarItem(Module.Sensors, "TMP", "69 °C"), new TaskbarItem(Module.Battery, "BAT", Fmt.Percent(0.45)),
            new TaskbarItem(Module.Claude, "5h", Fmt.Percent(0.78), 1), new TaskbarItem(Module.Claude, "7d", Fmt.Percent(0.31)),
        ], true, 999 * 1024, 88.8 * 1024 * 1024);
        var preview = new TaskbarWidget(IntPtr.Zero);
        preview.SavePreview(Path.Combine(directory, "taskbar-widget.png"), sample, new TaskbarLayout("Medium", false, false), lightTaskbar: false);
        preview.SavePreview(Path.Combine(directory, "taskbar-widget-light.png"), sample, new TaskbarLayout("Medium", false, false), lightTaskbar: true);
        preview.SavePreview(Path.Combine(directory, "taskbar-widget-compact.png"), sample, new TaskbarLayout("Medium", true, false), lightTaskbar: false);
        preview.SavePreview(Path.Combine(directory, "taskbar-widget-large.png"), sample, new TaskbarLayout("Large", false, true), lightTaskbar: false);
        preview.SavePreview(Path.Combine(directory, "taskbar-widget@2x.png"), sample, new TaskbarLayout("Medium", false, false), lightTaskbar: false, scale: 2);
        preview.SavePreview(Path.Combine(directory, "taskbar-widget-small.png"), sample, new TaskbarLayout("Small", false, false), lightTaskbar: false);
        Application.Current.Shutdown();
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _stop.Cancel();
        _history.Save();
        _traffic.Dispose();
        _sensors.Dispose();
        _tray.Dispose();
    }
}

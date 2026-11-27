using System.Windows;
using Marstek.Core.Monitoring;
using Marstek.Tray.Localization;

namespace Marstek.Tray;

public partial class App : Application
{
    private const string InstanceName = "MarstekMonitor";

    private readonly BatteryMonitor _monitor = new() { Log = NetworkLog.Write };
    private AlertTracker _alerts = new();
    private SingleInstance? _instance;
    private TrayIcon? _tray;
    private MainWindow? _window;

    public static new App Current => (App)Application.Current;

    public AppSettings Settings { get; private set; } = new();

    public MonitorState State => _monitor.State;

    /// <summary>A poll of the battery is running right now.</summary>
    public bool IsPolling => _monitor.IsPolling;

    /// <summary>Output power over the last hour, for the chart; kept across restarts.</summary>
    public PowerHistory OutputHistory { get; } = new();

    /// <summary>How long the slowest request of each poll took, in seconds (the same store, other unit); kept across restarts.</summary>
    public PowerHistory ReplyTimeHistory { get; } = new();

    private static readonly string HistoryPath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarstekMonitor", "output-history.json");

    private static readonly string ReplyTimePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarstekMonitor", "reply-time-history.json");

    private int _unsavedSamples;

    /// <summary>true when the app is really exiting (not just hiding the window).</summary>
    public bool IsExiting { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (TryRunServiceCommand(e.Args))
        {
            IsExiting = true;
            Shutdown();
            return;
        }

        try
        {
            if (e.Args.Contains("--enable-autostart"))
            {
                // First install from the MSI. A failure here must not prevent startup.
                try
                {
                    AutoStart.SetEnabled(true);
                    ServiceLog.Write($"enable-autostart: written, read back enabled={AutoStart.IsEnabled}");
                }
                catch (Exception ex)
                {
                    ServiceLog.Write($"enable-autostart failed: {ex.GetType().Name}: {ex.Message}");
                }
            }

            _instance = SingleInstance.TryAcquire(InstanceName);
            if (_instance is null)
            {
                // Already running — ask the first instance to show its window.
                SingleInstance.SignalShow(InstanceName);
                Shutdown();
                return;
            }
            _instance.ShowRequested += () => Dispatcher.InvokeAsync(ShowMainWindow);
            _instance.ExitRequested += () => Dispatcher.InvokeAsync(ExitApp);

            Settings = AppSettings.Load();
            Localizer.Set(Settings.Language);
            OutputHistory.Load(HistoryPath, DateTime.Now);
            ReplyTimeHistory.Load(ReplyTimePath, DateTime.Now);
            RebuildAlerts();

            _tray = new TrayIcon(_monitor.State, Settings.LowPercent);
            _tray.OpenRequested += ShowMainWindow;
            _tray.RefreshRequested += _monitor.RefreshNow;
            _tray.ExitRequested += ExitApp;

            _monitor.StateChanged += state => Dispatcher.InvokeAsync(() => OnStateChanged(state));
            _monitor.PollingChanged += polling => Dispatcher.InvokeAsync(() => _window?.ShowPolling(polling));

            var startMinimized = e.Args.Contains("--minimized");
            if (Settings.ToMonitorSettings() is { } monitorSettings)
            {
                await _monitor.StartAsync(monitorSettings);
                if (!startMinimized) ShowMainWindow();
            }
            else
            {
                // First run: no battery selected yet — open the window and search the network right away.
                ShowMainWindow();
                _window?.StartDiscovery();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(Localizer.Text.StartupFailed(ex.Message), "Marstek Monitor",
                MessageBoxButton.OK, MessageBoxImage.Error);
            IsExiting = true;
            Shutdown(1);
        }
    }

    /// <summary>
    /// UI-less service commands (called by the installer). No error dialogs —
    /// otherwise a silent install or uninstall would hang on a MessageBox.
    /// </summary>
    private bool TryRunServiceCommand(string[] args)
    {
        try
        {
            if (args.Length >= 2 && args[0] == "--preview")
            {
                // For development: tray icons and window snapshots into the given folder.
                IsExiting = true; // preview windows must close, not hide
                PreviewRenderer.Render(args[1]);
                return true;
            }

            if (args.Contains("--remove-autostart"))
            {
                // Uninstall: remove the autostart entry.
                AutoStart.SetEnabled(false);
                ServiceLog.Write($"remove-autostart: done, read back enabled={AutoStart.IsEnabled}");
                return true;
            }

            if (args.Contains("--exit"))
            {
                // Gracefully close the running instance (before an upgrade or uninstall).
                var signalled = SingleInstance.SignalExit(InstanceName);
                var exited = !signalled || SingleInstance.WaitForOtherProcessesToExit(TimeSpan.FromSeconds(10));
                ServiceLog.Write($"exit: running={signalled}, closed={exited}");
                return true;
            }
        }
        catch (Exception ex)
        {
            ServiceLog.Write($"service command failed: {ex.GetType().Name}: {ex.Message}");
            return true; // the service command failed — just exit
        }

        return false;
    }

    /// <summary>Saves the settings and restarts polling.</summary>
    public async Task ApplySettingsAsync(AppSettings settings)
    {
        Settings = settings;
        settings.Save();
        RebuildAlerts();

        if (settings.ToMonitorSettings() is { } monitorSettings)
            await _monitor.StartAsync(monitorSettings);
        else
            await _monitor.StopAsync();
    }

    /// <summary>Switches the interface language right away and remembers the choice (null — same as Windows).</summary>
    public void SetLanguage(string? code)
    {
        Settings.Language = code;
        Localizer.Set(code); // even if saving fails below, the switch works until the app restarts
        Settings.Save();
    }

    public void RefreshNow() => _monitor.RefreshNow();

    private void OnStateChanged(MonitorState state)
    {
        _tray?.Update(state, Settings.LowPercent);
        _window?.ShowState(state);

        var polled = false;
        if (state.Connection == ConnectionStatus.Online && state.ConsumptionW is { } output && state.LastUpdated is { } time)
        {
            OutputHistory.Add(time, output);
            polled = true;
        }

        // Every poll, answered or not: a request that timed out shows as a spike.
        if (state.SlowestCall is { } slowest && state.Connection is ConnectionStatus.Online or ConnectionStatus.Stale or ConnectionStatus.Offline)
        {
            ReplyTimeHistory.Add(state.Connection == ConnectionStatus.Online && state.LastUpdated is { } at ? at : DateTime.Now,
                slowest.TotalSeconds);
            polled = true;
        }

        if (polled && ++_unsavedSamples >= 10) // now and then, in case the app is killed rather than closed
            SaveHistory();
        _window?.ShowHistory(OutputHistory, ReplyTimeHistory);

        if (_alerts.Evaluate(state, DateTime.Now) is { } alert)
            _tray?.Notify(alert);
    }

    private void RebuildAlerts() =>
        _alerts = new AlertTracker
        {
            LowPercent = Settings.LowPercent,
            CriticalPercent = Settings.CriticalPercent,
        };

    private void ShowMainWindow()
    {
        _window ??= new MainWindow();
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void SaveHistory()
    {
        _unsavedSamples = 0;
        OutputHistory.Save(HistoryPath);
        ReplyTimeHistory.Save(ReplyTimePath);
    }

    private async void ExitApp()
    {
        IsExiting = true;
        SaveHistory();
        _tray?.Dispose(); // remove the tray icon right away
        _tray = null;
        await _monitor.DisposeAsync();
        _instance?.Dispose();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Windows sign-out: the window must not cancel closing.
        IsExiting = true;
        SaveHistory();
        _tray?.Dispose();
        base.OnSessionEnding(e);
    }
}

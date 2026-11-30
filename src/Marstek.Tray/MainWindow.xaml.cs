using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Marstek.Core;
using Marstek.Core.Monitoring;
using Marstek.Tray.Localization;

namespace Marstek.Tray;

public partial class MainWindow : Window
{
    // Level colors for the always-dark display
    private static readonly Brush GreenBrush = Frozen(Color.FromRgb(34, 197, 94));
    private static readonly Brush AmberBrush = Frozen(Color.FromRgb(245, 158, 11));
    private static readonly Brush RedBrush = Frozen(Color.FromRgb(239, 68, 68));
    private static readonly Brush GrayBrush = Frozen(Color.FromRgb(75, 85, 99));
    private static readonly Brush ErrorBrush = Frozen(Color.FromRgb(220, 38, 38));

    /// <summary>An item of the language list; Code null — same as Windows.</summary>
    private sealed record LanguageOption(string? Code, string Name);

    private bool _fillingLanguageBox;
    private bool _polling;
    private ConnectionStatus _shownConnection = ConnectionStatus.NotConfigured;

    public MainWindow()
    {
        InitializeComponent();
        SettingsExpander.IsExpanded = string.IsNullOrEmpty(App.Current.Settings.DeviceIp);
        OutputChart.Line = ChartBrush;
        OutputChart.ReplyLine = ReplyTimeBrush;
        OutputChart.Grid = (Brush)FindResource("DisplayTrack");
        OutputChart.Text = DisplayDim;
        ApplyTexts();
        LoadSettings(App.Current.Settings);
        ShowState(App.Current.State);
        ShowHistory(App.Current.OutputHistory, App.Current.ReplyTimeHistory);
        ShowPolling(App.Current.IsPolling);

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) AutoStartBox.IsChecked = AutoStart.IsEnabled;
        };

        CheckUpdatesBox.IsChecked = App.Current.Settings.CheckForUpdates;
        ShowUpdateStatus();

        Localizer.Changed += OnLanguageChanged;
        App.Current.UpdateStatusChanged += ShowUpdateStatus;
        Closed += (_, _) =>
        {
            Localizer.Changed -= OnLanguageChanged;
            App.Current.UpdateStatusChanged -= ShowUpdateStatus;
        };
    }

    /// <summary>Version line: the result of the last check, or a link to a newer release.</summary>
    private void ShowUpdateStatus()
    {
        var app = App.Current;
        VersionText.Text = T.AppVersion(App.CurrentVersionText);
        CheckUpdatesButton.IsEnabled = !app.IsCheckingForUpdates;

        if (app.AvailableUpdate is { } update && !app.IsCheckingForUpdates)
        {
            UpdateLinkRun.Text = T.DownloadUpdate(update.Version.ToString(3));
            UpdateLinkText.Visibility = Visibility.Visible;
            UpdateText.Visibility = Visibility.Collapsed;
        }
        else
        {
            UpdateLinkText.Visibility = Visibility.Collapsed;
            UpdateText.Text = app.UpdateStatus;
            UpdateText.Visibility = app.UpdateStatus.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void CheckUpdatesButton_Click(object sender, RoutedEventArgs e) =>
        await App.Current.CheckForUpdatesAsync(manual: false); // the result shows right here, no notification needed

    private void UpdateLink_Click(object sender, RoutedEventArgs e) => App.Current.OpenUpdatePage();

    private void CheckUpdatesBox_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            App.Current.SetCheckForUpdates(CheckUpdatesBox.IsChecked == true);
        }
        catch (Exception ex)
        {
            ShowMessage(T.CouldNotSave(ex.Message), isError: true);
        }
    }

    private static Strings T => Localizer.Text;

    /// <summary>The close button hides the window to the tray; the app exits from the icon menu.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.Current.IsExiting)
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }

    public void ShowState(MonitorState state)
    {
        var online = state.Connection == ConnectionStatus.Online;

        SocText.Text = state.Soc is { } soc ? $"{soc:0}" : "—";
        PercentText.Visibility = state.Soc is null ? Visibility.Collapsed : Visibility.Visible;
        SocText.Opacity = online ? 1 : 0.55;
        TrendText.Text = Capitalize(StateText.Trend(state));

        var batteryPower = online ? StateText.BatteryPower(state) : "";
        BatteryPowerText.Text = batteryPower;
        BatteryPowerText.Visibility = batteryPower.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BatteryPowerText.Foreground = state.BatteryPowerW > 0 ? GreenBrush : AmberBrush;

        Ring.Value = state.Soc ?? 0;
        Ring.Fill = LevelBrush(state, App.Current.Settings.LowPercent);
        Ring.IsCharging = online && state.Trend == ChargeTrend.Charging;

        EstimateText.Text = StateText.Estimate(state);
        EstimateText.Visibility = EstimateText.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        EnergyText.Text = StateText.Energy(state);
        StatusText.Text = StateText.Connection(state);
        RequestsText.Text = StateText.Requests(state);
        RequestsText.Visibility = RequestsText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _shownConnection = state.Connection;
        UpdateRefreshButton();

        // Input — everything coming in (grid, solar), output — what the station powers; lit up while power flows.
        InputText.Text = StateText.Power(state.InputW);
        OutputText.Text = StateText.Power(state.ConsumptionW);
        var inputActive = online && state.InputW > 0;
        var outputActive = online && state.ConsumptionW > 0;
        InputText.Foreground = inputActive ? GreenBrush : DisplayText;
        InputArrow.Stroke = inputActive ? GreenBrush : DisplayDim;
        OutputArrow.Stroke = outputActive ? DisplayText : DisplayDim;
        InputPanel.Opacity = OutputPanel.Opacity = online ? 1 : 0.55;
    }

    /// <summary>The refresh icon spins while a poll runs; the button is off meanwhile.</summary>
    public void ShowPolling(bool polling)
    {
        if (polling == _polling) return;
        _polling = polling;

        RefreshRotation.BeginAnimation(RotateTransform.AngleProperty, polling
            ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever }
            : null);
        UpdateRefreshButton();
    }

    private void UpdateRefreshButton() =>
        RefreshButton.IsEnabled = !_polling && _shownConnection != ConnectionStatus.NotConfigured;

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        ShowPolling(true); // at once, even if the poll waits a moment for the gap between requests
        App.Current.RefreshNow();
    }

    /// <summary>Redraws the output chart; also moves its time axis on to now.</summary>
    public void ShowHistory(PowerHistory output, PowerHistory replyTimes) =>
        OutputChart.Show(output.Samples, replyTimes.Samples, output.Window, DateTime.Now);

    private static readonly Brush ReplyTimeBrush = Frozen(Color.FromRgb(250, 204, 21));

    private static readonly Brush ChartBrush = Frozen(Color.FromRgb(96, 165, 250));

    private Brush DisplayText => (Brush)FindResource("DisplayText");
    private Brush DisplayDim => (Brush)FindResource("DisplayDim");

    /// <summary>Battery search on first run: if exactly one is found, save it right away.</summary>
    public async void StartDiscovery()
    {
        SettingsExpander.IsExpanded = true;
        await DiscoverAsync(saveIfSingle: true);
    }

    private void ApplyTexts()
    {
        // The title is the legend: each series in its line color.
        var culture = CultureInfo.CurrentCulture;
        ChartLabel.Inlines.Clear();
        ChartLabel.Inlines.Add(new Run(T.Output.ToUpper(culture)) { Foreground = ChartBrush });
        ChartLabel.Inlines.Add(new Run(" · "));
        ChartLabel.Inlines.Add(new Run(T.ReplyTime.ToUpper(culture)) { Foreground = ReplyTimeBrush });
        ChartLabel.Inlines.Add(new Run(" · " + T.LastHour.ToUpper(culture)));
        OutputChart.InvalidateVisual();
        InputLabel.Text = T.Input.ToUpper(CultureInfo.CurrentCulture);
        OutputLabel.Text = T.Output.ToUpper(CultureInfo.CurrentCulture);
        RefreshButton.ToolTip = T.RefreshNow;
        RequestsText.ToolTip = T.RequestsHint;
        SettingsHeader.Text = T.Settings;
        IpLabel.Text = T.BatteryIp;
        FindButton.Content = T.Find;
        PortLabel.Text = T.Port;
        IntervalLabel.Text = T.PollInterval;
        LowLabel.Text = T.WarnAt;
        CriticalLabel.Text = T.CriticalLevel;
        DodLabel.Text = T.DischargeDepth;
        DodLabel.ToolTip = T.DischargeDepthHint;
        DodBox.ToolTip = T.DischargeDepthHint;
        LanguageLabel.Text = T.Language;
        AutoStartBox.Content = T.StartWithWindows;
        CheckUpdatesBox.Content = T.CheckForUpdatesAutomatically;
        CheckUpdatesButton.Content = T.CheckForUpdates;
        SaveButton.Content = T.Save;
        FillLanguageBox();
    }

    /// <summary>"System default" plus every language in its own name; the first item follows the current language.</summary>
    private void FillLanguageBox()
    {
        var options = new List<LanguageOption> { new(null, T.SystemLanguage) };
        options.AddRange(Localizer.All.Select(language => new LanguageOption(language.Code, language.NativeName)));

        _fillingLanguageBox = true;
        try
        {
            LanguageBox.ItemsSource = options;
            LanguageBox.SelectedItem = options.FirstOrDefault(o => o.Code == App.Current.Settings.Language) ?? options[0];
        }
        finally
        {
            _fillingLanguageBox = false;
        }
    }

    private void OnLanguageChanged()
    {
        ApplyTexts();
        ShowState(App.Current.State);

        // Messages from before the switch would stay in the old language.
        MessageText.Text = "";
        DiscoveryText.Visibility = Visibility.Collapsed;
        UpdateText.Visibility = Visibility.Collapsed;
        VersionText.Text = T.AppVersion(App.CurrentVersionText);
        if (App.Current.AvailableUpdate is { } update)
            UpdateLinkRun.Text = T.DownloadUpdate(update.Version.ToString(3));
    }

    private void LanguageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingLanguageBox || LanguageBox.SelectedItem is not LanguageOption option) return;
        if (option.Code == App.Current.Settings.Language) return;

        // Switch once the list has finished its own selection change: switching refills the list.
        var code = option.Code;
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                App.Current.SetLanguage(code);
            }
            catch (Exception ex)
            {
                ShowMessage(T.CouldNotSave(ex.Message), isError: true);
            }
        });
    }

    private async void FindButton_Click(object sender, RoutedEventArgs e) => await DiscoverAsync(saveIfSingle: false);

    private async void SaveButton_Click(object sender, RoutedEventArgs e) => await SaveAsync();

    private void AutoStartBox_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AutoStart.SetEnabled(AutoStartBox.IsChecked == true);
        }
        catch (Exception ex)
        {
            ShowMessage(T.CouldNotChangeAutostart(ex.Message), isError: true);
            AutoStartBox.IsChecked = AutoStart.IsEnabled;
        }
    }

    private async Task DiscoverAsync(bool saveIfSingle)
    {
        FindButton.IsEnabled = false;
        ShowDiscovery(T.Searching);
        try
        {
            var port = int.TryParse(PortBox.Text, out var p) ? p : 30000;
            var devices = await MarstekDiscovery.DiscoverAsync(port, TimeSpan.FromSeconds(4));

            if (devices.Count == 0)
            {
                ShowDiscovery(T.BatteryNotFound);
                return;
            }

            IpBox.Text = devices[0].Address.ToString();
            var names = string.Join(", ", devices.Select(d => $"{d.Info?.Model ?? "Marstek"} ({d.Address})"));
            ShowDiscovery(devices.Count == 1 ? T.FoundOne(names) : T.FoundSeveral(names));

            if (saveIfSingle && devices.Count == 1)
                await SaveAsync();
        }
        catch (Exception ex)
        {
            ShowDiscovery(T.SearchFailed(ex.Message));
        }
        finally
        {
            FindButton.IsEnabled = true;
        }
    }

    private async Task SaveAsync()
    {
        if (!TryReadSettings(out var settings, out var error))
        {
            ShowMessage(error, isError: true);
            return;
        }

        SaveButton.IsEnabled = false;
        try
        {
            await App.Current.ApplySettingsAsync(settings);
            ShowMessage(T.Saved, isError: false);
        }
        catch (Exception ex)
        {
            ShowMessage(T.CouldNotSave(ex.Message), isError: true);
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void LoadSettings(AppSettings settings)
    {
        IpBox.Text = settings.DeviceIp ?? "";
        PortBox.Text = settings.DevicePort.ToString();
        IntervalBox.Text = settings.PollIntervalSeconds.ToString();
        LowBox.Text = settings.LowPercent.ToString();
        CriticalBox.Text = settings.CriticalPercent.ToString();
        DodBox.Text = settings.DischargeDepthPercent.ToString();
    }

    private bool TryReadSettings(out AppSettings settings, out string error)
    {
        settings = new AppSettings();
        error = "";

        if (!IPAddress.TryParse(IpBox.Text.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            error = T.InvalidIp;
            return false;
        }
        if (!TryReadInt(PortBox, 1, 65535, out var port))
        {
            error = T.InvalidPort;
            return false;
        }
        if (!TryReadInt(IntervalBox, AppSettings.MinIntervalSeconds, 3600, out var interval))
        {
            error = T.InvalidInterval(AppSettings.MinIntervalSeconds, 3600);
            return false;
        }
        if (!TryReadInt(LowBox, 0, 95, out var low) || !TryReadInt(CriticalBox, 0, 95, out var critical))
        {
            error = T.InvalidThresholds;
            return false;
        }
        if (low > 0 && critical > 0 && critical >= low)
        {
            error = T.CriticalNotBelowLow;
            return false;
        }
        if (!TryReadInt(DodBox, AppSettings.MinDischargeDepth, AppSettings.MaxDischargeDepth, out var dischargeDepth))
        {
            error = T.InvalidDischargeDepth(AppSettings.MinDischargeDepth, AppSettings.MaxDischargeDepth);
            return false;
        }

        settings = new AppSettings
        {
            DeviceIp = ip.ToString(),
            DevicePort = port,
            PollIntervalSeconds = interval,
            LowPercent = low,
            CriticalPercent = critical,
            DischargeDepthPercent = dischargeDepth,
            // Changed by their own controls, not by the Save button
            Language = App.Current.Settings.Language,
            CheckForUpdates = App.Current.Settings.CheckForUpdates,
            NotifiedUpdateVersion = App.Current.Settings.NotifiedUpdateVersion,
        };
        return true;
    }

    private static bool TryReadInt(TextBox box, int min, int max, out int value) =>
        int.TryParse(box.Text.Trim(), out value) && value >= min && value <= max;

    private void ShowMessage(string text, bool isError)
    {
        MessageText.Text = text;
        if (isError)
            MessageText.Foreground = ErrorBrush;
        else
            MessageText.ClearValue(TextBlock.ForegroundProperty); // text color from the theme (light or dark)
    }

    private void ShowDiscovery(string text)
    {
        DiscoveryText.Text = text;
        DiscoveryText.Visibility = Visibility.Visible;
    }

    private static Brush LevelBrush(MonitorState state, int lowPercent)
    {
        if (state.Soc is not { } soc || state.Connection == ConnectionStatus.Offline) return GrayBrush;
        if (soc <= (lowPercent > 0 ? lowPercent : 20)) return RedBrush;
        return soc < 50 ? AmberBrush : GreenBrush;
    }

    private static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

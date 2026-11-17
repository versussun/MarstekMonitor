using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Marstek.Core;
using Marstek.Core.Monitoring;

namespace Marstek.Tray;

public partial class MainWindow : Window
{
    private static readonly Brush GreenBrush = Frozen(Color.FromRgb(22, 163, 74));
    private static readonly Brush AmberBrush = Frozen(Color.FromRgb(217, 119, 6));
    private static readonly Brush RedBrush = Frozen(Color.FromRgb(220, 38, 38));
    private static readonly Brush GrayBrush = Frozen(Color.FromRgb(107, 114, 128));
    private static readonly Brush ErrorBrush = RedBrush;

    public MainWindow()
    {
        InitializeComponent();
        LoadSettings(App.Current.Settings);
        ShowState(App.Current.State);

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) AutoStartBox.IsChecked = AutoStart.IsEnabled;
        };
    }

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
        SocText.Text = StateText.Soc(state);
        SocText.Opacity = state.Connection == ConnectionStatus.Online ? 1 : 0.55;
        TrendText.Text = Capitalize(StateText.Trend(state.Trend));
        EnergyText.Text = StateText.Energy(state);
        StatusText.Text = StateText.Connection(state);
        SocBar.Value = state.Soc ?? 0;
        SocBar.Foreground = LevelBrush(state, App.Current.Settings.LowPercent);

        ConsumptionText.Text = StateText.Power(state.ConsumptionW);
        ChargeText.Text = StateText.Power(state.ChargeInputW);
        PowerPanel.Opacity = state.Connection == ConnectionStatus.Online ? 1 : 0.55;
    }

    /// <summary>Battery search on first run: if exactly one is found, save it right away.</summary>
    public async void StartDiscovery() => await DiscoverAsync(saveIfSingle: true);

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
            ShowMessage($"Could not change autostart: {ex.Message}", isError: true);
            AutoStartBox.IsChecked = AutoStart.IsEnabled;
        }
    }

    private async Task DiscoverAsync(bool saveIfSingle)
    {
        FindButton.IsEnabled = false;
        ShowDiscovery("Searching for the battery on the network…");
        try
        {
            var port = int.TryParse(PortBox.Text, out var p) ? p : 30000;
            var devices = await MarstekDiscovery.DiscoverAsync(port, TimeSpan.FromSeconds(4));

            if (devices.Count == 0)
            {
                ShowDiscovery("Battery not found. Enter its IP manually — you can find it in your router or the Marstek app.");
                return;
            }

            IpBox.Text = devices[0].Address.ToString();
            var names = string.Join(", ", devices.Select(d => $"{d.Info?.Model ?? "Marstek"} ({d.Address})"));
            ShowDiscovery(devices.Count == 1 ? $"Found {names}." : $"Found several: {names}. The first one is selected.");

            if (saveIfSingle && devices.Count == 1)
                await SaveAsync();
        }
        catch (Exception ex)
        {
            ShowDiscovery($"Search failed: {ex.Message}");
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
            ShowMessage("Saved", isError: false);
        }
        catch (Exception ex)
        {
            ShowMessage($"Could not save: {ex.Message}", isError: true);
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
    }

    private bool TryReadSettings(out AppSettings settings, out string error)
    {
        settings = new AppSettings();
        error = "";

        if (!IPAddress.TryParse(IpBox.Text.Trim(), out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            error = "Enter the battery IP, e.g. 192.168.1.63";
            return false;
        }
        if (!TryReadInt(PortBox, 1, 65535, out var port))
        {
            error = "Port must be a number from 1 to 65535";
            return false;
        }
        if (!TryReadInt(IntervalBox, AppSettings.MinIntervalSeconds, 3600, out var interval))
        {
            error = $"Poll interval must be {AppSettings.MinIntervalSeconds}–3600 seconds (the battery can't keep up with faster polling)";
            return false;
        }
        if (!TryReadInt(LowBox, 0, 95, out var low) || !TryReadInt(CriticalBox, 0, 95, out var critical))
        {
            error = "Thresholds must be 0–95 % (0 — disabled)";
            return false;
        }
        if (low > 0 && critical > 0 && critical >= low)
        {
            error = "The critical level must be below the warning threshold";
            return false;
        }

        settings = new AppSettings
        {
            DeviceIp = ip.ToString(),
            DevicePort = port,
            PollIntervalSeconds = interval,
            LowPercent = low,
            CriticalPercent = critical,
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
        text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

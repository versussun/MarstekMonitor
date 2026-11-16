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

    /// <summary>Крестик прячет окно в трей; приложение закрывается через меню значка.</summary>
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
    }

    /// <summary>Поиск батареи при первом запуске: если найдена одна — сразу сохраняем.</summary>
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
            ShowMessage($"Не удалось изменить автозапуск: {ex.Message}", isError: true);
            AutoStartBox.IsChecked = AutoStart.IsEnabled;
        }
    }

    private async Task DiscoverAsync(bool saveIfSingle)
    {
        FindButton.IsEnabled = false;
        ShowDiscovery("Ищу батарею в сети…");
        try
        {
            var port = int.TryParse(PortBox.Text, out var p) ? p : 30000;
            var devices = await MarstekDiscovery.DiscoverAsync(port, TimeSpan.FromSeconds(4));

            if (devices.Count == 0)
            {
                ShowDiscovery("Батарея не найдена. Введите IP вручную — он есть в роутере или приложении Marstek.");
                return;
            }

            IpBox.Text = devices[0].Address.ToString();
            var names = string.Join(", ", devices.Select(d => $"{d.Info?.Model ?? "Marstek"} ({d.Address})"));
            ShowDiscovery(devices.Count == 1 ? $"Найдена {names}." : $"Найдено несколько: {names}. Выбрана первая.");

            if (saveIfSingle && devices.Count == 1)
                await SaveAsync();
        }
        catch (Exception ex)
        {
            ShowDiscovery($"Поиск не удался: {ex.Message}");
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
            ShowMessage("Сохранено", isError: false);
        }
        catch (Exception ex)
        {
            ShowMessage($"Не удалось сохранить: {ex.Message}", isError: true);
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
            error = "Введите IP батареи, например 192.168.1.63";
            return false;
        }
        if (!TryReadInt(PortBox, 1, 65535, out var port))
        {
            error = "Порт — число от 1 до 65535";
            return false;
        }
        if (!TryReadInt(IntervalBox, AppSettings.MinIntervalSeconds, 3600, out var interval))
        {
            error = $"Опрос — от {AppSettings.MinIntervalSeconds} до 3600 секунд (чаще батарея не справляется)";
            return false;
        }
        if (!TryReadInt(LowBox, 0, 95, out var low) || !TryReadInt(CriticalBox, 0, 95, out var critical))
        {
            error = "Пороги — от 0 до 95 % (0 — выключено)";
            return false;
        }
        if (low > 0 && critical > 0 && critical >= low)
        {
            error = "Критический уровень должен быть ниже порога предупреждения";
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
            MessageText.ClearValue(TextBlock.ForegroundProperty); // цвет текста из темы (светлой или тёмной)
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

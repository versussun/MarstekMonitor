using System.Drawing;
using System.Windows.Forms;
using Marstek.Core.Monitoring;
using Microsoft.Win32;

namespace Marstek.Tray;

/// <summary>Значок в трее: процент заряда, подсказка, меню и уведомления.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _autoStartItem;
    private readonly SynchronizationContext? _uiContext;
    private Icon? _icon;
    private string? _iconKey;
    private MonitorState _lastState;
    private int _lastLowPercent;
    private bool _disposed;

    public TrayIcon(MonitorState initialState, int lowPercent)
    {
        _uiContext = SynchronizationContext.Current;
        _lastState = initialState;
        _lastLowPercent = lowPercent;

        var menu = new ContextMenuStrip();

        var open = new ToolStripMenuItem("Открыть", null, (_, _) => OpenRequested?.Invoke());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add(open);
        menu.Items.Add("Обновить сейчас", null, (_, _) => RefreshRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());

        _autoStartItem = new ToolStripMenuItem("Запускать вместе с Windows") { CheckOnClick = true };
        _autoStartItem.Click += (_, _) => AutoStart.SetEnabled(_autoStartItem.Checked);
        menu.Items.Add(_autoStartItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => ExitRequested?.Invoke());
        menu.Opening += (_, _) => _autoStartItem.Checked = AutoStart.IsEnabled;

        _notifyIcon = new NotifyIcon { ContextMenuStrip = menu };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
        };
        _notifyIcon.BalloonTipClicked += (_, _) => OpenRequested?.Invoke();

        Update(initialState, lowPercent);
        _notifyIcon.Visible = true;

        // Смена темы панели задач или масштаба экрана — перерисовать значок.
        SystemEvents.UserPreferenceChanged += OnSystemChanged;
        SystemEvents.DisplaySettingsChanged += OnSystemChanged;
    }

    public event Action? OpenRequested;
    public event Action? RefreshRequested;
    public event Action? ExitRequested;

    public void Update(MonitorState state, int lowPercent)
    {
        if (_disposed) return;
        _lastState = state;
        _lastLowPercent = lowPercent;

        var size = TrayIconRenderer.TraySize;
        var lightTaskbar = TaskbarTheme.IsLight;
        var key = TrayIconRenderer.Key(state, lowPercent, size, lightTaskbar);
        if (key != _iconKey)
        {
            var previous = _icon;
            _icon = TrayIconRenderer.RenderIcon(state, lowPercent, size, lightTaskbar);
            _notifyIcon.Icon = _icon;
            _iconKey = key;
            previous?.Dispose();
        }

        _notifyIcon.Text = StateText.Tooltip(state);
    }

    public void Notify(Alert alert)
    {
        var icon = alert.Kind == AlertKind.CriticalCharge ? ToolTipIcon.Error : ToolTipIcon.Warning;
        _notifyIcon.ShowBalloonTip(10_000, alert.Title, alert.Message, icon);
    }

    private void OnSystemChanged(object? sender, EventArgs e)
    {
        // SystemEvents может прийти с другого потока — обновляем значок в UI-потоке.
        if (_uiContext is not null)
            _uiContext.Post(_ => Update(_lastState, _lastLowPercent), null);
        else
            Update(_lastState, _lastLowPercent);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.UserPreferenceChanged -= OnSystemChanged;
        SystemEvents.DisplaySettingsChanged -= OnSystemChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon?.Dispose();
    }
}

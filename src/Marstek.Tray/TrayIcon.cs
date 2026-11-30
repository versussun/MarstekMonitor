using System.Drawing;
using System.Windows.Forms;
using Marstek.Core.Monitoring;
using Marstek.Core.Updates;
using Marstek.Tray.Localization;
using Microsoft.Win32;

namespace Marstek.Tray;

/// <summary>Tray icon: charge percentage, tooltip, menu and notifications.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _refreshItem;
    private readonly ToolStripMenuItem _autoStartItem;
    private readonly ToolStripMenuItem _checkUpdatesItem;
    private readonly ToolStripMenuItem _downloadUpdateItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly SynchronizationContext? _uiContext;
    private ReleaseInfo? _update;
    private bool _balloonIsUpdate;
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

        _openItem = new ToolStripMenuItem("", null, (_, _) => OpenRequested?.Invoke());
        _openItem.Font = new Font(_openItem.Font, FontStyle.Bold);
        menu.Items.Add(_openItem);
        _refreshItem = new ToolStripMenuItem("", null, (_, _) => RefreshRequested?.Invoke());
        menu.Items.Add(_refreshItem);
        menu.Items.Add(new ToolStripSeparator());

        _autoStartItem = new ToolStripMenuItem("") { CheckOnClick = true };
        _autoStartItem.Click += (_, _) => AutoStart.SetEnabled(_autoStartItem.Checked);
        menu.Items.Add(_autoStartItem);

        _checkUpdatesItem = new ToolStripMenuItem("", null, (_, _) => CheckForUpdatesRequested?.Invoke());
        menu.Items.Add(_checkUpdatesItem);
        _downloadUpdateItem = new ToolStripMenuItem("", null, (_, _) => DownloadUpdateRequested?.Invoke()) { Visible = false };
        _downloadUpdateItem.Font = new Font(_downloadUpdateItem.Font, FontStyle.Bold);
        menu.Items.Add(_downloadUpdateItem);

        menu.Items.Add(new ToolStripSeparator());
        _exitItem = new ToolStripMenuItem("", null, (_, _) => ExitRequested?.Invoke());
        menu.Items.Add(_exitItem);
        menu.Opening += (_, _) => _autoStartItem.Checked = AutoStart.IsEnabled;

        _notifyIcon = new NotifyIcon { ContextMenuStrip = menu };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
        };
        _notifyIcon.BalloonTipClicked += (_, _) =>
        {
            // The update notification leads to the download page, the others to the window.
            if (_balloonIsUpdate) DownloadUpdateRequested?.Invoke();
            else OpenRequested?.Invoke();
        };

        ApplyTexts();
        Update(initialState, lowPercent);
        _notifyIcon.Visible = true;

        Localizer.Changed += OnLanguageChanged;

        // Taskbar theme or display scale changed — redraw the icon.
        SystemEvents.UserPreferenceChanged += OnSystemChanged;
        SystemEvents.DisplaySettingsChanged += OnSystemChanged;
    }

    public event Action? OpenRequested;
    public event Action? RefreshRequested;
    public event Action? ExitRequested;
    public event Action? CheckForUpdatesRequested;
    public event Action? DownloadUpdateRequested;

    /// <summary>Shows "Download version X" in the menu while a newer release is available.</summary>
    public void ShowAvailableUpdate(ReleaseInfo? update)
    {
        if (_disposed) return;
        _update = update;
        _downloadUpdateItem.Visible = update is not null;
        ApplyTexts();
    }

    public void NotifyUpdate(ReleaseInfo update)
    {
        if (_disposed) return;
        _balloonIsUpdate = true;
        var text = Localizer.Text;
        _notifyIcon.ShowBalloonTip(10_000, text.UpdateAvailableTitle(update.Version.ToString(3)),
            text.UpdateAvailableMessage(App.CurrentVersionText), ToolTipIcon.Info);
    }

    /// <summary>Result of a manual update check: up to date or failed.</summary>
    public void NotifyInfo(string message)
    {
        if (_disposed) return;
        _balloonIsUpdate = false;
        _notifyIcon.ShowBalloonTip(5_000, "Marstek Monitor", message, ToolTipIcon.Info);
    }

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
        _balloonIsUpdate = false;
        var icon = alert.Kind == AlertKind.CriticalCharge ? ToolTipIcon.Error : ToolTipIcon.Warning;
        _notifyIcon.ShowBalloonTip(10_000, StateText.AlertTitle(alert), StateText.AlertMessage(alert), icon);
    }

    private void ApplyTexts()
    {
        var text = Localizer.Text;
        _openItem.Text = text.Open;
        _refreshItem.Text = text.RefreshNow;
        _autoStartItem.Text = text.StartWithWindows;
        _checkUpdatesItem.Text = text.CheckForUpdates;
        _downloadUpdateItem.Text = _update is { } update ? text.DownloadUpdate(update.Version.ToString(3)) : "";
        _exitItem.Text = text.Exit;
    }

    private void OnLanguageChanged()
    {
        if (_disposed) return;
        ApplyTexts();
        Update(_lastState, _lastLowPercent); // the tooltip
    }

    private void OnSystemChanged(object? sender, EventArgs e)
    {
        // SystemEvents may fire on another thread — update the icon on the UI thread.
        if (_uiContext is not null)
            _uiContext.Post(_ => Update(_lastState, _lastLowPercent), null);
        else
            Update(_lastState, _lastLowPercent);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Localizer.Changed -= OnLanguageChanged;
        SystemEvents.UserPreferenceChanged -= OnSystemChanged;
        SystemEvents.DisplaySettingsChanged -= OnSystemChanged;
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
        _icon?.Dispose();
    }
}

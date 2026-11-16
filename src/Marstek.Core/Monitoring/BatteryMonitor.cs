using System.Net;

namespace Marstek.Core.Monitoring;

public sealed record MonitorSettings(IPAddress DeviceIp, int DevicePort, TimeSpan Interval);

/// <summary>
/// Периодически опрашивает батарею (только Bat.GetStatus — минимальная нагрузка на Local API)
/// и публикует <see cref="MonitorState"/>. Событие приходит из пула потоков.
/// </summary>
public sealed class BatteryMonitor : IAsyncDisposable
{
    private readonly SemaphoreSlim _refreshSignal = new(0, 1);
    private readonly TrendTracker _trend = new();
    private CancellationTokenSource? _cts;
    private Task _loop = Task.CompletedTask;

    public event Action<MonitorState>? StateChanged;

    public MonitorState State { get; private set; } = MonitorState.NotConfigured;

    /// <summary>Запускает опрос с новыми настройками (перезапускает, если уже работает).</summary>
    public async Task StartAsync(MonitorSettings settings)
    {
        await StopAsync();

        _trend.Reset();
        Publish(MonitorState.Connecting);

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _loop = Task.Run(() => RunAsync(settings, token), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        if (_cts is null) return;

        await _cts.CancelAsync();
        try
        {
            await _loop;
        }
        catch (OperationCanceledException)
        {
        }

        _cts.Dispose();
        _cts = null;
    }

    /// <summary>Опросить батарею прямо сейчас, не дожидаясь интервала.</summary>
    public void RefreshNow()
    {
        try
        {
            _refreshSignal.Release();
        }
        catch (SemaphoreFullException)
        {
            // обновление уже запрошено
        }
    }

    private async Task RunAsync(MonitorSettings settings, CancellationToken ct)
    {
        using var client = new MarstekUdpClient(settings.DeviceIp, new MarstekClientOptions
        {
            DevicePort = settings.DevicePort,
            LocalPort = 0, // проверено на Venus E V3 FW 150: отвечает на порт-источник
        });

        while (!ct.IsCancellationRequested)
        {
            await PollOnceAsync(client, settings, ct);

            using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var delay = Task.Delay(settings.Interval, waitCts.Token);
            var refresh = _refreshSignal.WaitAsync(waitCts.Token);
            await Task.WhenAny(delay, refresh);
            await waitCts.CancelAsync();
        }
    }

    private async Task PollOnceAsync(MarstekUdpClient client, MonitorSettings settings, CancellationToken ct)
    {
        try
        {
            var battery = await client.GetBatteryStatusAsync(ct);
            var now = DateTime.Now;
            var trend = _trend.Update(battery.RemainingWh, now);

            Publish(new MonitorState(
                ConnectionStatus.Online,
                battery.Soc,
                battery.RemainingWh,
                battery.RatedWh,
                battery.TemperatureC,
                trend,
                now,
                LastError: null));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var now = DateTime.Now;
            var previous = State;

            // Пропуск одного-двух опросов — обычное дело для Local API, поэтому
            // сначала показываем «данные устарели» и только потом «нет связи».
            var staleLimit = TimeSpan.FromTicks(Math.Max(settings.Interval.Ticks * 3, TimeSpan.FromMinutes(3).Ticks));
            var connection = previous.LastUpdated is { } last && now - last < staleLimit
                ? ConnectionStatus.Stale
                : ConnectionStatus.Offline;

            Publish(previous with { Connection = connection, LastError = ex.Message });
        }
    }

    private void Publish(MonitorState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _refreshSignal.Dispose();
    }
}

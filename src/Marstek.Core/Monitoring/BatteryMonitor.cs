using System.Net;

namespace Marstek.Core.Monitoring;

/// <param name="DischargeDepthPercent">DOD set on the battery (default 88): it stops discharging at 100 − DOD %.</param>
public sealed record MonitorSettings(IPAddress DeviceIp, int DevicePort, TimeSpan Interval, int DischargeDepthPercent = 88);

/// <summary>
/// Polls the battery periodically (Bat.GetStatus for the charge, ES.GetStatus for power flows)
/// and publishes <see cref="MonitorState"/>. The event is raised on a thread-pool thread.
/// </summary>
public sealed class BatteryMonitor : IAsyncDisposable
{
    private readonly SemaphoreSlim _refreshSignal = new(0, 1);
    private readonly TrendTracker _trend = new();
    private readonly RuntimeEstimator _estimator = new();
    private CancellationTokenSource? _cts;
    private Task _loop = Task.CompletedTask;

    /// <summary>Longest pause between polls while the battery is silent.</summary>
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(10);

    public event Action<MonitorState>? StateChanged;

    /// <summary>Connection log: every request, its latency and retries, pauses after failures. Called on a thread-pool thread.</summary>
    public Action<string>? Log { get; set; }

    /// <summary>
    /// Pause before the next poll. While the battery is silent (perhaps rebooting) it is not
    /// bombarded every interval: the pause doubles after each failed poll, up to <see cref="MaxBackoff"/>.
    /// </summary>
    public static TimeSpan NextPollDelay(TimeSpan interval, int consecutiveFailures)
    {
        if (consecutiveFailures <= 0) return interval;

        var cap = interval > MaxBackoff ? interval : MaxBackoff;
        var factor = Math.Pow(2, Math.Min(consecutiveFailures, 20));
        var delay = TimeSpan.FromTicks((long)Math.Min(interval.Ticks * factor, cap.Ticks));
        return delay;
    }

    public MonitorState State { get; private set; } = MonitorState.NotConfigured;

    /// <summary>Starts polling with new settings (restarts if already running).</summary>
    public async Task StartAsync(MonitorSettings settings)
    {
        await StopAsync();

        _trend.Reset();
        _estimator.Reset();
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

    /// <summary>Poll the battery right now instead of waiting for the interval.</summary>
    public void RefreshNow()
    {
        try
        {
            _refreshSignal.Release();
        }
        catch (SemaphoreFullException)
        {
            // a refresh is already pending
        }
    }

    private async Task RunAsync(MonitorSettings settings, CancellationToken ct)
    {
        using var client = new MarstekUdpClient(settings.DeviceIp, new MarstekClientOptions
        {
            DevicePort = settings.DevicePort,
            LocalPort = 0, // verified on Venus E V3 FW 150: it replies to the source port
            CallCompleted = report => Log?.Invoke(Describe(report)),
        });

        WriteLog($"start: {settings.DeviceIp}:{settings.DevicePort}, every {settings.Interval.TotalSeconds:0} s, local port {client.LocalPort}");

        var failures = 0;
        DateTime? silentSince = null;

        while (!ct.IsCancellationRequested)
        {
            if (await PollOnceAsync(client, settings, ct))
            {
                if (silentSince is { } since)
                    WriteLog($"battery answers again after {Minutes(DateTime.Now - since)} of silence");
                failures = 0;
                silentSince = null;
            }
            else
            {
                silentSince ??= DateTime.Now;
                failures++;
            }

            var pause = NextPollDelay(settings.Interval, failures);
            if (failures > 0)
                WriteLog($"no reply ({failures} poll(s) in a row) — next poll in {Minutes(pause)}");

            using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var delay = Task.Delay(pause, waitCts.Token);
            var refresh = _refreshSignal.WaitAsync(waitCts.Token);
            await Task.WhenAny(delay, refresh);
            await waitCts.CancelAsync();
        }
    }

    private void WriteLog(string message)
    {
        try
        {
            Log?.Invoke(message);
        }
        catch
        {
            // logging must never break polling
        }
    }

    private static string Describe(CallReport r) => r switch
    {
        { Success: false } => $"{r.Method}: NO REPLY ({r.AttemptsSent} attempt(s), {r.Latency.TotalSeconds:0.0} s)",
        { AnsweredAttempt: var a } when a == r.AttemptsSent && a == 1 => $"{r.Method}: ok {r.Latency.TotalSeconds:0.00} s",
        _ => $"{r.Method}: ok {r.Latency.TotalSeconds:0.00} s — reply to attempt {r.AnsweredAttempt} of {r.AttemptsSent}",
    };

    private static string Minutes(TimeSpan t) =>
        t.TotalMinutes >= 1 ? $"{t.TotalMinutes:0.#} min" : $"{t.TotalSeconds:0} s";

    /// <summary>One poll; false — the battery did not answer Bat.GetStatus.</summary>
    private async Task<bool> PollOnceAsync(MarstekUdpClient client, MonitorSettings settings, CancellationToken ct)
    {
        try
        {
            var battery = await client.GetBatteryStatusAsync(ct);
            var es = await TryGetEsStatusAsync(client, ct);
            var now = DateTime.Now;
            var whTrend = _trend.Update(battery.RemainingWh, now);
            var previous = State;

            var state = new MonitorState(
                ConnectionStatus.Online,
                battery.Soc,
                battery.RemainingWh,
                battery.RatedWh,
                battery.TemperatureC,
                whTrend,
                now,
                LastError: null)
            {
                // ES.GetStatus sometimes misses the first attempt — until the next poll,
                // keep showing the previous power values instead of dashes.
                OffGridPowerW = es is null ? previous.OffGridPowerW : es.OffGridPowerW,
                GridPowerW = es is null ? previous.GridPowerW : es.OnGridPowerW,
                PvPowerW = es is null ? previous.PvPowerW : es.PvPowerW,
            };

            // With power data the direction is known at once; the Wh trend is only the fallback.
            if (_estimator.Update(state, settings.DischargeDepthPercent) is { } reading)
                state = state with { Trend = reading.Trend, Estimate = reading.Estimate, GridPresent = reading.GridPresent, BatteryPowerW = reading.BatteryPowerW };

            Publish(state);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var now = DateTime.Now;
            var previous = State;

            // Missing one or two polls is normal for the Local API, so show
            // "data is stale" first and only later "no connection".
            var staleLimit = TimeSpan.FromTicks(Math.Max(settings.Interval.Ticks * 3, TimeSpan.FromMinutes(3).Ticks));
            var connection = previous.LastUpdated is { } last && now - last < staleLimit
                ? ConnectionStatus.Stale
                : ConnectionStatus.Offline;

            Publish(previous with { Connection = connection, LastError = ex.Message });
            return false;
        }
    }

    /// <summary>
    /// Power flows (consumption, charging). The charge percentage matters more, so a failure here
    /// does not mark the battery as unavailable — it simply returns null.
    /// </summary>
    private static async Task<EsStatus?> TryGetEsStatusAsync(MarstekUdpClient client, CancellationToken ct)
    {
        try
        {
            return await client.GetEsStatusAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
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

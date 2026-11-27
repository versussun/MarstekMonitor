using System.Net;

namespace Marstek.Core.Monitoring;

/// <param name="DischargeDepthPercent">DOD set on the battery (default 88): it stops discharging at 100 − DOD %.</param>
public sealed record MonitorSettings(IPAddress DeviceIp, int DevicePort, TimeSpan Interval, int DischargeDepthPercent = 88);

/// <summary>
/// Polls the battery periodically and publishes <see cref="MonitorState"/>. Every poll asks ES.GetStatus
/// (charge and power flows); Bat.GetStatus (exact remaining Wh, temperature) is asked only when it is
/// needed — see <see cref="BatteryStatusSchedule"/>. Events are raised on a thread-pool thread.
/// </summary>
public sealed class BatteryMonitor : IAsyncDisposable
{
    private readonly SemaphoreSlim _refreshSignal = new(0, 1);
    private readonly TrendTracker _trend = new();
    private readonly RuntimeEstimator _estimator = new();
    private readonly ChargeComposer _charge = new();
    private CancellationTokenSource? _cts;
    private Task _loop = Task.CompletedTask;
    private DateTime? _lastBatteryStatusAttempt;
    private int _manualRefresh;

    /// <summary>Longest pause between polls while the battery is silent.</summary>
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(10);

    public event Action<MonitorState>? StateChanged;

    /// <summary>Raised with true when a poll starts and false when it ends.</summary>
    public event Action<bool>? PollingChanged;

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
        return TimeSpan.FromTicks((long)Math.Min(interval.Ticks * factor, cap.Ticks));
    }

    public MonitorState State { get; private set; } = MonitorState.NotConfigured;

    /// <summary>A poll is running right now.</summary>
    public bool IsPolling { get; private set; }

    /// <summary>Starts polling with new settings (restarts if already running).</summary>
    public async Task StartAsync(MonitorSettings settings)
    {
        await StopAsync();

        _trend.Reset();
        _estimator.Reset();
        _charge.Reset();
        _lastBatteryStatusAttempt = null;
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

    /// <summary>Poll the battery right now instead of waiting for the interval, asking for everything.</summary>
    public void RefreshNow()
    {
        Volatile.Write(ref _manualRefresh, 1);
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
        var calls = new List<CallReport>();
        using var client = new MarstekUdpClient(settings.DeviceIp, new MarstekClientOptions
        {
            DevicePort = settings.DevicePort,
            LocalPort = 0, // verified on Venus E V3 FW 150: it replies to the source port
            CallCompleted = report =>
            {
                calls.Add(report);
                WriteLog(Describe(report));
            },
        });

        WriteLog($"start: {settings.DeviceIp}:{settings.DevicePort}, every {settings.Interval.TotalSeconds:0} s, local port {client.LocalPort}");

        var failures = 0;
        DateTime? silentSince = null;

        while (!ct.IsCancellationRequested)
        {
            var manual = Interlocked.Exchange(ref _manualRefresh, 0) == 1;
            calls.Clear();

            SetPolling(true);
            bool answered;
            try
            {
                answered = await PollOnceAsync(client, settings, manual, calls, ct);
            }
            finally
            {
                SetPolling(false);
            }

            if (answered)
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

    /// <summary>One poll; false — the battery answered nothing.</summary>
    private async Task<bool> PollOnceAsync(MarstekUdpClient client, MonitorSettings settings, bool manual,
        List<CallReport> calls, CancellationToken ct)
    {
        string? error = null;

        async Task<T?> TryCall<T>(Func<CancellationToken, Task<T>> call) where T : class
        {
            try
            {
                return await call(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                error = ex.Message;
                return null;
            }
        }

        var es = await TryCall(client.GetEsStatusAsync);

        BatteryStatus? battery = null;
        if (BatteryStatusSchedule.IsDue(
                DateTime.Now,
                _lastBatteryStatusAttempt,
                manual,
                esAnswered: es?.Soc is not null,
                onlyBackupSocketDraws: es is not null && _estimator.OnlyBackupSocketDraws(es.OnGridPowerW, es.OffGridPowerW),
                hasReference: _estimator.HasReference))
        {
            // Counted from the attempt, not the reply: a battery that keeps failing Bat.GetStatus
            // must not get it every poll.
            _lastBatteryStatusAttempt = DateTime.Now;
            battery = await TryCall(client.GetBatteryStatusAsync);
        }

        var now = DateTime.Now;
        var previous = State;

        if (es is null && battery is null)
        {
            // Missing one or two polls is normal for the Local API, so show
            // "data is stale" first and only later "no connection".
            var staleLimit = TimeSpan.FromTicks(Math.Max(settings.Interval.Ticks * 3, TimeSpan.FromMinutes(3).Ticks));
            var connection = previous.LastUpdated is { } last && now - last < staleLimit
                ? ConnectionStatus.Stale
                : ConnectionStatus.Offline;

            Publish(previous with { Connection = connection, LastError = error, LastCalls = calls.ToArray() });
            return false;
        }

        var charge = _charge.Compose(es, battery);
        var whTrend = _trend.Update(charge.RemainingWh, now);

        var state = new MonitorState(
            ConnectionStatus.Online,
            charge.Soc,
            charge.RemainingWh,
            charge.RatedWh,
            charge.TemperatureC,
            whTrend,
            now,
            LastError: null)
        {
            // ES.GetStatus sometimes misses a poll — until the next one,
            // keep showing the previous power values instead of dashes.
            OffGridPowerW = es is null ? previous.OffGridPowerW : es.OffGridPowerW,
            GridPowerW = es is null ? previous.GridPowerW : es.OnGridPowerW,
            PvPowerW = es is null ? previous.PvPowerW : es.PvPowerW,
            RemainingWhFresh = charge.RemainingWhFresh,
            LastCalls = calls.ToArray(),
        };

        // With power data the direction is known at once; the Wh trend is only the fallback.
        if (_estimator.Update(state, settings.DischargeDepthPercent) is { } reading)
            state = state with { Trend = reading.Trend, Estimate = reading.Estimate, GridPresent = reading.GridPresent, BatteryPowerW = reading.BatteryPowerW };

        Publish(state);
        return true;
    }

    private void SetPolling(bool polling)
    {
        IsPolling = polling;
        try
        {
            PollingChanged?.Invoke(polling);
        }
        catch
        {
            // a UI hiccup must never stop polling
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
        _ => $"{r.Method}: ok {r.Latency.TotalSeconds:0.00} s — reply to attempt {r.AnsweredAttempt} of {r.AttemptsSent}, {r.TotalTime.TotalSeconds:0.0} s in all",
    };

    private static string Minutes(TimeSpan t) =>
        t.TotalMinutes >= 1 ? $"{t.TotalMinutes:0.#} min" : $"{t.TotalSeconds:0} s";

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

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Marstek.Core;

public sealed class MarstekClientOptions
{
    /// <summary>Local API UDP port on the battery (configured in the Marstek app).</summary>
    public int DevicePort { get; init; } = 30000;

    /// <summary>
    /// Local port for receiving responses. null — same as the battery's port
    /// (some Venus firmware replies to that port rather than the source port), 0 — random.
    /// </summary>
    public int? LocalPort { get; init; }

    /// <summary>
    /// How long to wait for a response per attempt. The battery's network module is weak and sometimes
    /// answers after several seconds; resending too early only makes it process the same request twice.
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How many times to retry a request that got no response.</summary>
    public int Retries { get; init; } = 1;

    /// <summary>Minimum pause between requests — the Local API is easy to overload.</summary>
    public TimeSpan MinInterval { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>Debug output of every packet.</summary>
    public Action<string>? Trace { get; init; }

    /// <summary>Called after every request (success or timeout) — for the connection log.</summary>
    public Action<CallReport>? CallCompleted { get; init; }
}

/// <param name="Method">Local API method.</param>
/// <param name="AttemptsSent">How many times the request was sent.</param>
/// <param name="AnsweredAttempt">Which attempt (1-based) the reply belongs to; null — no reply.</param>
/// <param name="Latency">Time from sending the answered attempt to its reply; for a timeout — total time spent.</param>
/// <param name="TotalTime">
/// How long the request took as a whole: from the first send to the reply, retries included
/// (the pause kept between requests is not counted); for a timeout — until giving up.
/// </param>
public sealed record CallReport(string Method, int AttemptsSent, int? AnsweredAttempt, TimeSpan Latency, TimeSpan TotalTime)
{
    public bool Success => AnsweredAttempt is not null;
}

/// <summary>
/// Marstek Local API client (JSON-RPC over UDP).
/// Requests are sent strictly one at a time; responses are matched by id.
/// </summary>
public sealed partial class MarstekUdpClient : IDisposable
{
    private readonly UdpClient _udp;
    private readonly IPEndPoint _device;
    private readonly MarstekClientOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastSentUtc = DateTime.MinValue;
    private int _nextId = Random.Shared.Next(1, 10_000);

    public MarstekUdpClient(IPAddress deviceIp, MarstekClientOptions? options = null)
    {
        _options = options ?? new MarstekClientOptions();
        _device = new IPEndPoint(deviceIp, _options.DevicePort);
        _udp = UdpSockets.Create(_options.LocalPort ?? _options.DevicePort);
    }

    public IPEndPoint Device => _device;

    public int LocalPort => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;

    public Task<BatteryStatus> GetBatteryStatusAsync(CancellationToken ct = default) =>
        CallAsync<BatteryStatus>("Bat.GetStatus", new { id = 0 }, ct);

    public Task<EsStatus> GetEsStatusAsync(CancellationToken ct = default) =>
        CallAsync<EsStatus>("ES.GetStatus", new { id = 0 }, ct);

    public Task<DeviceInfo> GetDeviceInfoAsync(CancellationToken ct = default) =>
        CallAsync<DeviceInfo>("Marstek.GetDevice", new { ble_mac = "0" }, ct);

    public async Task<T> CallAsync<T>(string method, object? parameters = null, CancellationToken ct = default) =>
        MarstekResponse.Parse<T>(await CallRawAsync(method, parameters, ct));

    /// <summary>
    /// Sends a request and returns the raw JSON response.
    /// Throws <see cref="TimeoutException"/> if the device did not answer any attempt.
    /// </summary>
    public async Task<string> CallRawAsync(string method, object? parameters = null, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // Accept a response to any attempt: a late reply to the first one is fine too.
            // id → (attempt number, when it was sent)
            var sent = new Dictionary<int, (int Attempt, DateTime SentUtc)>();
            DateTime? firstSentUtc = null;

            for (var attempt = 1; attempt <= _options.Retries + 1; attempt++)
            {
                var id = Interlocked.Increment(ref _nextId);

                await ThrottleAsync(ct);
                var payload = JsonSerializer.SerializeToUtf8Bytes(
                    new { id, method, @params = parameters ?? new { id = 0 } });
                await _udp.SendAsync(payload, _device, ct);
                _lastSentUtc = DateTime.UtcNow;
                firstSentUtc ??= _lastSentUtc;
                sent[id] = (attempt, _lastSentUtc);
                _options.Trace?.Invoke($"→ {_device} (local port {LocalPort}): {Encoding.UTF8.GetString(payload)}");

                var (response, answeredId) = await TryReceiveAsync(sent.Keys, ct);
                if (response is not null)
                {
                    var answered = sent[answeredId];
                    var now = DateTime.UtcNow;
                    Report(new CallReport(method, attempt, answered.Attempt, now - answered.SentUtc, now - firstSentUtc.Value));
                    return response;
                }

                _options.Trace?.Invoke($"no response to attempt {attempt}");
            }

            var spent = DateTime.UtcNow - (firstSentUtc ?? DateTime.UtcNow);
            Report(new CallReport(method, _options.Retries + 1, null, spent, spent));
            throw new TimeoutException(
                $"Device {_device} did not respond to {method} ({_options.Retries + 1} attempts).");
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Report(CallReport report)
    {
        try
        {
            _options.CallCompleted?.Invoke(report);
        }
        catch
        {
            // logging must never break polling
        }
    }

    private async Task<(string? Response, int Id)> TryReceiveAsync(ICollection<int> expectedIds, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_options.Timeout);

        try
        {
            while (true)
            {
                var packet = await _udp.ReceiveAsync(timeout.Token);
                var text = Encoding.UTF8.GetString(packet.Buffer);
                _options.Trace?.Invoke($"← {packet.RemoteEndPoint}: {text}");

                if (!packet.RemoteEndPoint.Address.Equals(_device.Address))
                    continue; // packet from another device

                if (TryGetResponseId(text, out var id) && expectedIds.Contains(id))
                    return (text, id);

                // Someone else's request (e.g. from the Marstek app) or a late reply to an earlier call.
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, 0);
        }
    }

    private async Task ThrottleAsync(CancellationToken ct)
    {
        var wait = _lastSentUtc + _options.MinInterval - DateTime.UtcNow;
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, ct);
    }

    /// <summary>Extracts the id from a response. Requests (with a method field) are not responses.</summary>
    private static bool TryGetResponseId(string json, out int id)
    {
        id = 0;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.TryGetProperty("method", out _))
                return false;
            if (!root.TryGetProperty("id", out var idElement))
                return false;

            return idElement.ValueKind switch
            {
                JsonValueKind.Number => idElement.TryGetInt32(out id),
                JsonValueKind.String => int.TryParse(idElement.GetString(), out id),
                _ => false,
            };
        }
        catch (JsonException)
        {
            // The device occasionally sends invalid JSON — try to pull the id out with a regex.
            if (json.Contains("\"method\"")) return false;
            var match = IdRegex().Match(json);
            return match.Success && int.TryParse(match.Groups[1].Value, out id);
        }
    }

    [GeneratedRegex("\"id\"\\s*:\\s*\"?(\\d+)")]
    private static partial Regex IdRegex();

    public void Dispose()
    {
        _udp.Dispose();
        _gate.Dispose();
    }
}

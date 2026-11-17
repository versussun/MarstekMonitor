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

    /// <summary>How long to wait for a response per attempt.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>How many times to retry a request that got no response.</summary>
    public int Retries { get; init; } = 2;

    /// <summary>Minimum pause between requests — the Local API is easy to overload.</summary>
    public TimeSpan MinInterval { get; init; } = TimeSpan.FromMilliseconds(700);

    /// <summary>Debug output of every packet.</summary>
    public Action<string>? Trace { get; init; }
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
            var sentIds = new HashSet<int>();

            for (var attempt = 0; attempt <= _options.Retries; attempt++)
            {
                var id = Interlocked.Increment(ref _nextId);
                sentIds.Add(id);

                await ThrottleAsync(ct);
                var payload = JsonSerializer.SerializeToUtf8Bytes(
                    new { id, method, @params = parameters ?? new { id = 0 } });
                await _udp.SendAsync(payload, _device, ct);
                _lastSentUtc = DateTime.UtcNow;
                _options.Trace?.Invoke($"→ {_device} (local port {LocalPort}): {Encoding.UTF8.GetString(payload)}");

                var response = await TryReceiveAsync(sentIds, ct);
                if (response is not null) return response;

                _options.Trace?.Invoke($"no response to attempt {attempt + 1}");
            }

            throw new TimeoutException(
                $"Device {_device} did not respond to {method} ({_options.Retries + 1} attempts).");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> TryReceiveAsync(HashSet<int> expectedIds, CancellationToken ct)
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
                    return text;

                // Someone else's request (e.g. from the Marstek app) or a late reply to an earlier call.
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null;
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

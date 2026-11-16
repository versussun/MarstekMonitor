using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Marstek.Core;

public sealed class MarstekClientOptions
{
    /// <summary>UDP-порт Local API на батарее (задаётся в приложении Marstek).</summary>
    public int DevicePort { get; init; } = 30000;

    /// <summary>
    /// Локальный порт для приёма ответов. null — такой же, как у батареи
    /// (Venus часто отвечает именно на него, а не на порт-источник), 0 — случайный.
    /// </summary>
    public int? LocalPort { get; init; }

    /// <summary>Сколько ждать ответа на одну попытку.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Сколько раз повторить запрос, если ответа нет.</summary>
    public int Retries { get; init; } = 2;

    /// <summary>Минимальная пауза между запросами — Local API легко перегрузить.</summary>
    public TimeSpan MinInterval { get; init; } = TimeSpan.FromMilliseconds(700);

    /// <summary>Отладочный вывод всех пакетов.</summary>
    public Action<string>? Trace { get; init; }
}

/// <summary>
/// Клиент Marstek Local API (JSON-RPC поверх UDP).
/// Запросы выполняются строго по одному, ответы сопоставляются по id.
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
    /// Отправляет запрос и возвращает сырой JSON ответа.
    /// Бросает <see cref="TimeoutException"/>, если устройство не ответило ни на одну попытку.
    /// </summary>
    public async Task<string> CallRawAsync(string method, object? parameters = null, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            // Принимаем ответ на любую из попыток: запоздавший ответ на первую тоже годится.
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
                _options.Trace?.Invoke($"→ {_device} (локальный порт {LocalPort}): {Encoding.UTF8.GetString(payload)}");

                var response = await TryReceiveAsync(sentIds, ct);
                if (response is not null) return response;

                _options.Trace?.Invoke($"нет ответа на попытку {attempt + 1}");
            }

            throw new TimeoutException(
                $"Устройство {_device} не ответило на {method} (попыток: {_options.Retries + 1}).");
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
                    continue; // пакет от другого устройства

                if (TryGetResponseId(text, out var id) && expectedIds.Contains(id))
                    return text;

                // Чужой запрос (например, от приложения Marstek) или запоздавший ответ на прошлый вызов.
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

    /// <summary>Достаёт id из ответа. Запросы (с полем method) ответами не считаются.</summary>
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
            // Устройство иногда шлёт невалидный JSON — пробуем вытащить id регуляркой.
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

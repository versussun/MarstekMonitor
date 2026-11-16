using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Marstek.Core;

/// <summary>Поиск устройств Marstek в локальной сети через UDP broadcast.</summary>
public static class MarstekDiscovery
{
    public static async Task<IReadOnlyList<DiscoveredDevice>> DiscoverAsync(
        int port = 30000,
        TimeSpan? listenFor = null,
        Action<string>? trace = null,
        CancellationToken ct = default)
    {
        using var udp = UdpSockets.Create(port, enableBroadcast: true);
        var request = JsonSerializer.SerializeToUtf8Bytes(
            new { id = 0, method = "Marstek.GetDevice", @params = new { ble_mac = "0" } });

        // 255.255.255.255 в Windows уходит только через один адаптер,
        // поэтому шлём ещё и на broadcast-адрес каждой подсети.
        var targets = GetSubnetBroadcasts().Append(IPAddress.Broadcast).Distinct().ToList();

        var found = new Dictionary<IPAddress, DiscoveredDevice>();
        using var listenCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        listenCts.CancelAfter(listenFor ?? TimeSpan.FromSeconds(4));

        var receiving = ReceiveLoopAsync(udp, found, trace, listenCts.Token);

        // Две волны: UDP может потеряться.
        for (var round = 0; round < 2; round++)
        {
            foreach (var address in targets)
            {
                try
                {
                    await udp.SendAsync(request, new IPEndPoint(address, port), ct);
                    trace?.Invoke($"→ broadcast {address}:{port}");
                }
                catch (SocketException ex)
                {
                    trace?.Invoke($"не удалось отправить на {address}: {ex.Message}");
                }
            }
            await Task.Delay(500, ct);
        }

        await receiving;
        return found.Values.ToList();
    }

    private static async Task ReceiveLoopAsync(
        UdpClient udp, Dictionary<IPAddress, DiscoveredDevice> found,
        Action<string>? trace, CancellationToken ct)
    {
        try
        {
            while (true)
            {
                var packet = await udp.ReceiveAsync(ct);
                var text = Encoding.UTF8.GetString(packet.Buffer);
                trace?.Invoke($"← {packet.RemoteEndPoint}: {text}");

                // Свой же broadcast и чужие запросы содержат method и не содержат result.
                if (!text.Contains("\"result\"")) continue;

                DeviceInfo? info = null;
                try
                {
                    info = MarstekResponse.Parse<DeviceInfo>(text);
                }
                catch (Exception ex) when (ex is MarstekApiException or JsonException)
                {
                    // Устройство ответило, но формат неожиданный — сохраним сырой ответ.
                }

                found[packet.RemoteEndPoint.Address] = new DiscoveredDevice(packet.RemoteEndPoint.Address, info, text);
            }
        }
        catch (OperationCanceledException)
        {
            // время ожидания вышло
        }
    }

    private static IEnumerable<IPAddress> GetSubnetBroadcasts()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;

                var ip = unicast.Address.GetAddressBytes();
                var mask = unicast.IPv4Mask.GetAddressBytes();
                if (mask.All(b => b == 0)) continue;

                var broadcast = new byte[4];
                for (var i = 0; i < 4; i++)
                    broadcast[i] = (byte)(ip[i] | ~mask[i]);

                yield return new IPAddress(broadcast);
            }
        }
    }
}

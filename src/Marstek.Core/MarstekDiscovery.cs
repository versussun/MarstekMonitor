using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Marstek.Core;

/// <summary>Finds Marstek devices on the local network via UDP broadcast.</summary>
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

        // On Windows 255.255.255.255 goes out through one adapter only,
        // so also send to the broadcast address of every subnet.
        var targets = GetSubnetBroadcasts().Append(IPAddress.Broadcast).Distinct().ToList();

        var found = new Dictionary<IPAddress, DiscoveredDevice>();
        using var listenCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        listenCts.CancelAfter(listenFor ?? TimeSpan.FromSeconds(4));

        var receiving = ReceiveLoopAsync(udp, found, trace, listenCts.Token);

        // Two rounds: UDP packets can get lost.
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
                    trace?.Invoke($"could not send to {address}: {ex.Message}");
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

                // Our own broadcast and other requests contain method and no result.
                if (!text.Contains("\"result\"")) continue;

                DeviceInfo? info = null;
                try
                {
                    info = MarstekResponse.Parse<DeviceInfo>(text);
                }
                catch (Exception ex) when (ex is MarstekApiException or JsonException)
                {
                    // The device answered in an unexpected format — keep the raw response.
                }

                found[packet.RemoteEndPoint.Address] = new DiscoveredDevice(packet.RemoteEndPoint.Address, info, text);
            }
        }
        catch (OperationCanceledException)
        {
            // listening time is over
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

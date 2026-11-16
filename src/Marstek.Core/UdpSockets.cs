using System.Net;
using System.Net.Sockets;

namespace Marstek.Core;

internal static class UdpSockets
{
    /// <summary>Создаёт UDP-сокет, привязанный к локальному порту (0 — случайный).</summary>
    public static UdpClient Create(int localPort, bool enableBroadcast = false)
    {
        var udp = new UdpClient(AddressFamily.InterNetwork);

        if (OperatingSystem.IsWindows())
        {
            // Без этого Windows после ICMP "port unreachable" начинает ронять
            // ReceiveAsync с ConnectionReset, и сокет становится бесполезным.
            const int SIO_UDP_CONNRESET = -1744830452;
            udp.Client.IOControl(SIO_UDP_CONNRESET, [0, 0, 0, 0], null);
        }

        udp.EnableBroadcast = enableBroadcast;

        try
        {
            udp.Client.Bind(new IPEndPoint(IPAddress.Any, localPort));
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            udp.Dispose();
            throw new InvalidOperationException(
                $"Локальный UDP-порт {localPort} уже занят другой программой.", ex);
        }

        return udp;
    }
}

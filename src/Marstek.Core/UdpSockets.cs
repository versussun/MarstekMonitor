using System.Net;
using System.Net.Sockets;

namespace Marstek.Core;

internal static class UdpSockets
{
    /// <summary>Creates a UDP socket bound to a local port (0 — random).</summary>
    public static UdpClient Create(int localPort, bool enableBroadcast = false)
    {
        var udp = new UdpClient(AddressFamily.InterNetwork);

        if (OperatingSystem.IsWindows())
        {
            // Without this, after an ICMP "port unreachable" Windows starts failing
            // ReceiveAsync with ConnectionReset and the socket becomes useless.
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
                $"Local UDP port {localPort} is already in use by another program.", ex);
        }

        return udp;
    }
}

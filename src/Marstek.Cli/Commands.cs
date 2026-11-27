using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Marstek.Core;

namespace Marstek.Cli;

internal static class Commands
{
    /// <summary>Read-only commands — nothing on the battery is changed.</summary>
    private static readonly string[] ReadMethods =
    [
        "Marstek.GetDevice",
        "Wifi.GetStatus",
        "BLE.GetStatus",
        "Bat.GetStatus",
        "ES.GetStatus",
        "ES.GetMode",
        "EM.GetStatus",
    ];

    public static int Help()
    {
        Console.WriteLine("""
            marstek — checks the connection to a Marstek battery over the Local API (read-only)

              discover [--port 30000] [--wait 4]
                  find batteries on the network via broadcast

              probe <IP> [--port 30000] [--out responses]
                  find out which port the replies come to and save the replies of all read commands

              watch <IP> [--port 30000] [--local-port N] [--interval 60]
                  watch the charge level; --local-port 0 means a random port, defaults to --port

              --verbose   show all UDP packets
            """);
        return 0;
    }

    public static async Task<int> DiscoverAsync(CliArgs cli, CancellationToken ct)
    {
        var port = cli.Int("port", 30000);
        var wait = cli.Int("wait", 4);

        Out.Title($"Searching for Marstek devices (UDP {port}, waiting {wait} s)");
        var devices = await MarstekDiscovery.DiscoverAsync(port, TimeSpan.FromSeconds(wait), Trace(cli), ct);

        if (devices.Count == 0)
        {
            Out.Warn("Nothing found.");
            Console.WriteLine("""
                  • Some Venus E V3 firmware versions don't answer broadcasts — take the IP from your router
                    or the Marstek app and run: marstek probe <IP>
                  • Make sure the Local API is enabled and its port matches --port.
                  • Windows Firewall must allow inbound UDP for this program.
                """);
            return 2;
        }

        foreach (var d in devices)
        {
            var info = d.Info;
            Out.Ok($"  {d.Address,-15}  {info?.Model ?? "?"}  firmware {info?.Firmware?.ToString() ?? "?"}  Wi-Fi: {info?.WifiName ?? "?"}");
        }

        Console.WriteLine();
        Console.WriteLine("Next: marstek probe <IP>");
        return 0;
    }

    public static async Task<int> ProbeAsync(CliArgs cli, CancellationToken ct)
    {
        var ip = cli.RequireIp();
        var port = cli.Int("port", 30000);
        var outDir = Path.GetFullPath(cli.Text("out") ?? "responses");
        var trace = Trace(cli);

        Out.Title($"Checking the connection to {ip}:{port}");
        Console.WriteLine("Step 1. Which port the battery sends its replies to");

        int? localPort = null;
        foreach (var (label, candidate) in new[] { ("random local port", 0), ($"local port {port}", port) })
        {
            Console.Write($"  {label,-26} ");
            try
            {
                using var client = new MarstekUdpClient(ip, new MarstekClientOptions
                {
                    DevicePort = port,
                    LocalPort = candidate,
                    Retries = 1,
                    Trace = trace,
                });
                var sw = Stopwatch.StartNew();
                await client.CallRawAsync("Bat.GetStatus", new { id = 0 }, ct);
                Out.Ok($"replied in {sw.ElapsedMilliseconds} ms");
                localPort ??= candidate;
            }
            catch (TimeoutException)
            {
                Out.Fail("no response");
            }
            catch (InvalidOperationException ex)
            {
                Out.Fail(ex.Message);
            }

            await Task.Delay(4000, ct); // the battery's network module is weak — do not rush it
        }

        if (localPort is null)
        {
            Console.WriteLine();
            Out.Warn("The battery is not responding. Things to check:");
            Console.WriteLine($"""
                  1. The Local API is enabled and the battery's port matches --port ({port}).
                     On some Venus E V3 firmware versions the port is fixed (e.g. 28416) —
                     look it up in the Marstek app or in the BLE Test Tool.
                  2. The IP is correct (your router's client list or marstek discover).
                  3. Windows Firewall allows inbound UDP for this program.
                  4. The Marstek app on your phone is closed — while it is active, the battery
                     sometimes stops answering on the Local API.
                  5. Run with --verbose to see all packets.
                """);
            return 2;
        }

        Console.WriteLine();
        Console.WriteLine($"Step 2. Reading data and saving the replies to {outDir}");
        Directory.CreateDirectory(outDir);
        var responses = new Dictionary<string, string>();

        using (var api = new MarstekUdpClient(ip, new MarstekClientOptions
        {
            DevicePort = port,
            LocalPort = localPort,
            Trace = trace,
        }))
        {
            foreach (var method in ReadMethods)
            {
                object parameters = method == "Marstek.GetDevice" ? new { ble_mac = "0" } : new { id = 0 };
                Console.Write($"  {method,-18} ");
                try
                {
                    var raw = await api.CallRawAsync(method, parameters, ct);
                    responses[method] = raw;
                    await File.WriteAllTextAsync(Path.Combine(outDir, method + ".json"), MarstekJson.PrettyPrint(raw), ct);

                    if (MarstekResponse.IsError(raw)) Out.Warn("the device returned an error (see the file)");
                    else Out.Ok("ok");
                }
                catch (TimeoutException)
                {
                    Out.Fail("no response");
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("Summary");
        Show<DeviceInfo>(responses, "Marstek.GetDevice", d =>
            Console.WriteLine($"  Model: {d.Model}, firmware {d.Firmware}, Wi-Fi {d.WifiName}"));
        Show<BatteryStatus>(responses, "Bat.GetStatus", b =>
            Console.WriteLine($"  Charge: {F(b.Soc)} % ({F(b.RemainingWh)} of {F(b.RatedWh)} Wh), {F(b.TemperatureC)} °C"));
        Show<EsStatus>(responses, "ES.GetStatus", e =>
            Console.WriteLine($"  ES: SOC {F(e.Soc)} %, battery power " +
                              (e.BatteryPowerW is null ? "— (the firmware does not report bat_power)" : $"{F(e.BatteryPowerW)} W")));
        Console.WriteLine($"  Local port for the app: {(localPort == 0 ? "any" : localPort.ToString())}");
        return 0;
    }

    public static async Task<int> WatchAsync(CliArgs cli, CancellationToken ct)
    {
        var ip = cli.RequireIp();
        var port = cli.Int("port", 30000);
        int? localPort = cli.Has("local-port") ? cli.Int("local-port", 0) : null;
        var interval = Math.Max(60, cli.Int("interval", 60));

        using var api = new MarstekUdpClient(ip, new MarstekClientOptions
        {
            DevicePort = port,
            LocalPort = localPort,
            Trace = Trace(cli),
        });

        Out.Title($"Polling {ip}:{port} every {interval} s (local port {api.LocalPort}). Ctrl+C to exit.");
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(interval));

        do
        {
            var time = DateTime.Now.ToString("HH:mm:ss");
            try
            {
                var bat = await api.GetBatteryStatusAsync(ct);

                EsStatus? es = null;
                try
                {
                    es = await api.GetEsStatusAsync(ct);
                }
                catch (Exception ex) when (ex is TimeoutException or MarstekApiException)
                {
                    // Some V3 firmware versions don't answer ES.GetStatus — SOC comes from Bat.GetStatus
                }

                var power = es?.BatteryPowerW is { } p ? $"{F(p)} W" : "—";
                Console.WriteLine(
                    $"{time}  SOC {F(bat.Soc),5} %  {F(bat.RemainingWh)}/{F(bat.RatedWh)} Wh  {F(bat.TemperatureC)} °C  battery {power}");
            }
            catch (TimeoutException)
            {
                Out.Fail($"{time}  no response");
            }
            catch (MarstekApiException ex)
            {
                Out.Fail($"{time}  {ex.Message}");
            }
        }
        while (await timer.WaitForNextTickAsync(ct));

        return 0;
    }

    private static void Show<T>(Dictionary<string, string> responses, string method, Action<T> show)
    {
        if (!responses.TryGetValue(method, out var raw)) return;
        try
        {
            show(MarstekResponse.Parse<T>(raw));
        }
        catch (Exception ex) when (ex is MarstekApiException or JsonException)
        {
            Out.Warn($"  {method}: could not parse ({ex.Message})");
        }
    }

    private static Action<string>? Trace(CliArgs cli) =>
        cli.Has("verbose") ? text => Out.Dim("    · " + text) : null;

    private static string F(double? value) =>
        value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—";
}

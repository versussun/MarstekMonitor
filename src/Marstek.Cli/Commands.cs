using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Marstek.Core;

namespace Marstek.Cli;

internal static class Commands
{
    /// <summary>Только команды чтения — ничего на батарее не меняем.</summary>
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
            marstek — проверка связи с батареей Marstek по Local API (только чтение)

              discover [--port 30000] [--wait 4]
                  найти батареи в сети через broadcast

              probe <IP> [--port 30000] [--out responses]
                  выяснить, на какой порт приходят ответы, и сохранить ответы всех команд чтения

              watch <IP> [--port 30000] [--local-port N] [--interval 60]
                  следить за зарядом; --local-port 0 — случайный порт, по умолчанию равен --port

              --verbose   показывать все UDP-пакеты
            """);
        return 0;
    }

    public static async Task<int> DiscoverAsync(CliArgs cli, CancellationToken ct)
    {
        var port = cli.Int("port", 30000);
        var wait = cli.Int("wait", 4);

        Out.Title($"Поиск устройств Marstek (UDP {port}, ожидание {wait} с)");
        var devices = await MarstekDiscovery.DiscoverAsync(port, TimeSpan.FromSeconds(wait), Trace(cli), ct);

        if (devices.Count == 0)
        {
            Out.Warn("Ничего не найдено.");
            Console.WriteLine("""
                  • Venus E V3 на некоторых прошивках не отвечает на broadcast — возьмите IP из роутера
                    или приложения Marstek и запустите: marstek probe <IP>
                  • Проверьте, что Local API включён и порт совпадает с --port.
                  • Брандмауэр Windows должен пропускать входящий UDP для этой программы.
                """);
            return 2;
        }

        foreach (var d in devices)
        {
            var info = d.Info;
            Out.Ok($"  {d.Address,-15}  {info?.Model ?? "?"}  прошивка {info?.Firmware?.ToString() ?? "?"}  Wi-Fi: {info?.WifiName ?? "?"}");
        }

        Console.WriteLine();
        Console.WriteLine("Дальше: marstek probe <IP>");
        return 0;
    }

    public static async Task<int> ProbeAsync(CliArgs cli, CancellationToken ct)
    {
        var ip = cli.RequireIp();
        var port = cli.Int("port", 30000);
        var outDir = Path.GetFullPath(cli.Text("out") ?? "responses");
        var trace = Trace(cli);

        Out.Title($"Проверка связи с {ip}:{port}");
        Console.WriteLine("Шаг 1. На какой порт батарея присылает ответы");

        int? localPort = null;
        foreach (var (label, candidate) in new[] { ("случайный локальный порт", 0), ($"локальный порт {port}", port) })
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
                Out.Ok($"ответ за {sw.ElapsedMilliseconds} мс");
                localPort ??= candidate;
            }
            catch (TimeoutException)
            {
                Out.Fail("нет ответа");
            }
            catch (InvalidOperationException ex)
            {
                Out.Fail(ex.Message);
            }

            await Task.Delay(1500, ct);
        }

        if (localPort is null)
        {
            Console.WriteLine();
            Out.Warn("Батарея не отвечает. Что проверить:");
            Console.WriteLine($"""
                  1. Local API включён, порт на батарее совпадает с --port ({port}).
                     У Venus E V3 на некоторых прошивках порт фиксирован (например 28416) —
                     посмотрите его в приложении Marstek или в BLE Test Tool.
                  2. IP верный (список клиентов в роутере или marstek discover).
                  3. Брандмауэр Windows пропускает входящий UDP для этой программы.
                  4. Приложение Marstek на телефоне закрыто — пока оно активно, батарея
                     иногда перестаёт отвечать по Local API.
                  5. Запустите с --verbose, чтобы увидеть все пакеты.
                """);
            return 2;
        }

        Console.WriteLine();
        Console.WriteLine($"Шаг 2. Читаю данные и сохраняю ответы в {outDir}");
        Directory.CreateDirectory(outDir);
        var responses = new Dictionary<string, string>();

        using (var api = new MarstekUdpClient(ip, new MarstekClientOptions
        {
            DevicePort = port,
            LocalPort = localPort,
            MinInterval = TimeSpan.FromSeconds(1.5),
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

                    if (MarstekResponse.IsError(raw)) Out.Warn("устройство вернуло ошибку (см. файл)");
                    else Out.Ok("ок");
                }
                catch (TimeoutException)
                {
                    Out.Fail("нет ответа");
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("Итог");
        Show<DeviceInfo>(responses, "Marstek.GetDevice", d =>
            Console.WriteLine($"  Модель: {d.Model}, прошивка {d.Firmware}, Wi-Fi {d.WifiName}"));
        Show<BatteryStatus>(responses, "Bat.GetStatus", b =>
            Console.WriteLine($"  Заряд: {F(b.Soc)} % ({F(b.RemainingWh)} из {F(b.RatedWh)} Wh), {F(b.TemperatureC)} °C"));
        Show<EsStatus>(responses, "ES.GetStatus", e =>
            Console.WriteLine($"  ES: SOC {F(e.Soc)} %, мощность батареи " +
                              (e.BatteryPowerW is null ? "— (прошивка не отдаёт bat_power)" : $"{F(e.BatteryPowerW)} W")));
        Console.WriteLine($"  Локальный порт для приложения: {(localPort == 0 ? "любой" : localPort.ToString())}");
        return 0;
    }

    public static async Task<int> WatchAsync(CliArgs cli, CancellationToken ct)
    {
        var ip = cli.RequireIp();
        var port = cli.Int("port", 30000);
        int? localPort = cli.Has("local-port") ? cli.Int("local-port", 0) : null;
        var interval = Math.Max(10, cli.Int("interval", 60));

        using var api = new MarstekUdpClient(ip, new MarstekClientOptions
        {
            DevicePort = port,
            LocalPort = localPort,
            Trace = Trace(cli),
        });

        Out.Title($"Опрос {ip}:{port} каждые {interval} с (локальный порт {api.LocalPort}). Ctrl+C — выход.");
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
                    // ES.GetStatus у части прошивок V3 не отвечает — SOC берём из Bat.GetStatus
                }

                var power = es?.BatteryPowerW is { } p ? $"{F(p)} W" : "—";
                Console.WriteLine(
                    $"{time}  SOC {F(bat.Soc),5} %  {F(bat.RemainingWh)}/{F(bat.RatedWh)} Wh  {F(bat.TemperatureC)} °C  батарея {power}");
            }
            catch (TimeoutException)
            {
                Out.Fail($"{time}  нет ответа");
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
            Out.Warn($"  {method}: не удалось разобрать ({ex.Message})");
        }
    }

    private static Action<string>? Trace(CliArgs cli) =>
        cli.Has("verbose") ? text => Out.Dim("    · " + text) : null;

    private static string F(double? value) =>
        value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—";
}

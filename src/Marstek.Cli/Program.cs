using System.Text;
using Marstek.Cli;

Console.OutputEncoding = Encoding.UTF8;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

try
{
    var cli = CliArgs.Parse(args);
    return cli.Command switch
    {
        "discover" => await Commands.DiscoverAsync(cli, cts.Token),
        "probe" => await Commands.ProbeAsync(cli, cts.Token),
        "watch" => await Commands.WatchAsync(cli, cts.Token),
        _ => Commands.Help(),
    };
}
catch (OperationCanceledException)
{
    return 0;
}
catch (Exception ex)
{
    Out.Fail($"Ошибка: {ex.Message}");
    return 1;
}

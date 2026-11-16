using System.Net;

namespace Marstek.Cli;

/// <summary>Простейший разбор аргументов: команда, позиционные значения и --ключи.</summary>
internal sealed class CliArgs
{
    private static readonly HashSet<string> Flags = new(StringComparer.OrdinalIgnoreCase) { "verbose" };
    private readonly Dictionary<string, string?> _options = new(StringComparer.OrdinalIgnoreCase);

    public string Command { get; private init; } = "help";
    public List<string> Positional { get; } = [];

    public static CliArgs Parse(string[] args)
    {
        var result = new CliArgs { Command = args.Length > 0 ? args[0].ToLowerInvariant() : "help" };

        for (var i = 1; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--"))
            {
                var key = arg[2..];
                string? value = null;
                if (!Flags.Contains(key) && i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                    value = args[++i];
                result._options[key] = value;
            }
            else
            {
                result.Positional.Add(arg);
            }
        }

        return result;
    }

    public bool Has(string key) => _options.ContainsKey(key);

    public string? Text(string key) => _options.GetValueOrDefault(key);

    public int Int(string key, int defaultValue)
    {
        if (!_options.TryGetValue(key, out var value)) return defaultValue;
        return int.TryParse(value, out var n)
            ? n
            : throw new ArgumentException($"--{key}: ожидалось число, получено '{value}'");
    }

    public IPAddress RequireIp() =>
        Positional.Count > 0 && IPAddress.TryParse(Positional[0], out var ip)
            ? ip
            : throw new ArgumentException("Укажите IP батареи, например: marstek probe 192.168.1.50");
}

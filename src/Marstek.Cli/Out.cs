namespace Marstek.Cli;

/// <summary>Цветной вывод в консоль.</summary>
internal static class Out
{
    public static void Ok(string text) => Line(text, ConsoleColor.Green);
    public static void Warn(string text) => Line(text, ConsoleColor.Yellow);
    public static void Fail(string text) => Line(text, ConsoleColor.Red);
    public static void Dim(string text) => Line(text, ConsoleColor.DarkGray);

    public static void Title(string text)
    {
        Console.WriteLine();
        Line(text, ConsoleColor.Cyan);
    }

    private static void Line(string text, ConsoleColor color)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }
}

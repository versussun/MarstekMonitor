using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Marstek.Core;

/// <summary>Настройки JSON под особенности Marstek Local API.</summary>
public static class MarstekJson
{
    /// <summary>
    /// Терпимый к типам парсинг: документация местами расходится с примерами
    /// (например, soc описан как string, а приходит числом), поэтому принимаем оба варианта.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new FlexibleBoolConverter() },
    };

    private static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Форматирует JSON с отступами; если это не JSON — возвращает как есть.</summary>
    public static string PrettyPrint(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, PrettyOptions);
        }
        catch (JsonException)
        {
            return json;
        }
    }
}

/// <summary>bool, который может прийти как true/false, 1/0, "true" или "1".</summary>
internal sealed class FlexibleBoolConverter : JsonConverter<bool>
{
    public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number => reader.TryGetDouble(out var d) && d != 0,
            JsonTokenType.String => ParseString(reader.GetString()),
            _ => throw new JsonException($"Не удалось прочитать bool из {reader.TokenType}"),
        };

    public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) =>
        writer.WriteBooleanValue(value);

    private static bool ParseString(string? s)
    {
        if (bool.TryParse(s, out var b)) return b;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n != 0;
    }
}

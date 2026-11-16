using System.Text.Json;

namespace Marstek.Core;

/// <summary>Ошибка, которую вернуло устройство (поле error в ответе) или некорректный ответ.</summary>
public sealed class MarstekApiException(int code, string message, string raw)
    : Exception(code != 0 ? $"Marstek API {code}: {message}" : message)
{
    public int Code { get; } = code;
    public string Raw { get; } = raw;
}

/// <summary>Разбор сырых ответов устройства.</summary>
public static class MarstekResponse
{
    /// <summary>Возвращает содержимое result или бросает <see cref="MarstekApiException"/>.</summary>
    public static JsonElement GetResult(string raw)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(raw);
        }
        catch (JsonException ex)
        {
            throw new MarstekApiException(-32700, $"Некорректный JSON от устройства: {ex.Message}", raw);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var error))
            {
                var code = error.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci) ? ci : 0;
                var message = error.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                throw new MarstekApiException(code, message, raw);
            }

            if (!root.TryGetProperty("result", out var result))
                throw new MarstekApiException(0, "В ответе нет поля result", raw);

            return result.Clone();
        }
    }

    /// <summary>Разбирает result в типизированную модель.</summary>
    public static T Parse<T>(string raw) =>
        GetResult(raw).Deserialize<T>(MarstekJson.Options)
        ?? throw new MarstekApiException(0, "Пустой result", raw);

    /// <summary>Есть ли в ответе поле error.</summary>
    public static bool IsError(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.TryGetProperty("error", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}

using System.Text.Json;

namespace Marstek.Core;

/// <summary>An error returned by the device (the error field of a response) or a malformed response.</summary>
public sealed class MarstekApiException(int code, string message, string raw)
    : Exception(code != 0 ? $"Marstek API {code}: {message}" : message)
{
    public int Code { get; } = code;
    public string Raw { get; } = raw;
}

/// <summary>Parsing of raw device responses.</summary>
public static class MarstekResponse
{
    /// <summary>Returns the content of result or throws <see cref="MarstekApiException"/>.</summary>
    public static JsonElement GetResult(string raw)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(raw);
        }
        catch (JsonException ex)
        {
            throw new MarstekApiException(-32700, $"Invalid JSON from the device: {ex.Message}", raw);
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
                throw new MarstekApiException(0, "The response has no result field", raw);

            return result.Clone();
        }
    }

    /// <summary>Parses result into a typed model.</summary>
    public static T Parse<T>(string raw) =>
        GetResult(raw).Deserialize<T>(MarstekJson.Options)
        ?? throw new MarstekApiException(0, "Empty result", raw);

    /// <summary>Whether the response has an error field.</summary>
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

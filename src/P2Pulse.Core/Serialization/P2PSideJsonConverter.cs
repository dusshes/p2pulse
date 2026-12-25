using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using P2Pulse.Core.Models;

namespace P2Pulse.Core.Serialization;

/// <summary>
/// Читает сторону как "0"/"1" (а также как Buy/Sell) и всегда записывает её кодом из P2P API.
/// </summary>
public sealed class P2PSideJsonConverter : JsonConverter<P2PSide>
{
    public override P2PSide Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Number when reader.TryGetInt32(out var code) => FromCode(code),
            JsonTokenType.String => ParseString(reader.GetString()),
            _ => throw new JsonException($"Expected side as \"0\", \"1\", \"Buy\" or \"Sell\"; got {reader.TokenType}."),
        };
    }

    public override void Write(Utf8JsonWriter writer, P2PSide value, JsonSerializerOptions options)
    {
        if (!Enum.IsDefined(value))
        {
            throw new JsonException($"Unknown P2P side value: {(int)value}.");
        }

        writer.WriteStringValue(((int)value).ToString(CultureInfo.InvariantCulture));
    }

    private static P2PSide ParseString(string? value)
    {
        return value?.Trim().ToUpperInvariant() switch
        {
            "0" or "BUY" => P2PSide.Buy,
            "1" or "SELL" => P2PSide.Sell,
            _ => throw new JsonException($"Expected side as \"0\", \"1\", \"Buy\" or \"Sell\"; got \"{value}\"."),
        };
    }

    private static P2PSide FromCode(int code)
    {
        return code switch
        {
            0 => P2PSide.Buy,
            1 => P2PSide.Sell,
            _ => throw new JsonException($"Expected side code 0 or 1; got {code}."),
        };
    }
}

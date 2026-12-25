using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace P2Pulse.Collectors.Bybit;

/// <summary>
/// Bybit в публичном ответе отдаёт цены и объёмы строками, а число сделок и процент —
/// числами. В документации типы части полей отличаются, поэтому принимаем оба варианта.
/// </summary>
internal sealed class FlexibleDecimalJsonConverter : JsonConverter<decimal>
{
    private const NumberStyles SupportedStyles = NumberStyles.Number | NumberStyles.AllowExponent;

    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetDecimal(out var numericValue))
        {
            return numericValue;
        }

        if (reader.TokenType == JsonTokenType.String
            && decimal.TryParse(reader.GetString(), SupportedStyles, CultureInfo.InvariantCulture, out var stringValue))
        {
            return stringValue;
        }

        throw new JsonException($"Expected a decimal number or numeric string; got {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}

internal sealed class FlexibleInt32JsonConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var numericValue))
        {
            return numericValue;
        }

        if (reader.TokenType == JsonTokenType.String
            && int.TryParse(reader.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var stringValue))
        {
            return stringValue;
        }

        throw new JsonException($"Expected an integer or integer string; got {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(value);
    }
}

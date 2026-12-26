using System.Globalization;
using System.Text.Json;

namespace P2Pulse.Collectors.Serialization;

/// <summary>
/// Мягкое чтение необязательных полей стакана. Биржи присылают флаги то bool,
/// то числом 0/1, то строкой, а отсутствующее поле не должно ломать весь снимок.
/// </summary>
internal static class OptionalJson
{
    private const NumberStyles DecimalStyles = NumberStyles.Number | NumberStyles.AllowExponent;

    public static bool? TryGetBool(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number when value.TryGetDecimal(out var numeric) => numeric != 0m,
            JsonValueKind.String => TryParseBool(value.GetString()),
            _ => null,
        };
    }

    public static decimal? TryGetDecimal(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var numeric))
        {
            return numeric;
        }

        if (value.ValueKind == JsonValueKind.String
            && decimal.TryParse(value.GetString(), DecimalStyles, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    public static int? TryGetInt32(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt32(out var numeric))
            {
                return numeric;
            }

            if (value.TryGetDecimal(out var decimalNumber))
            {
                return ToInt32(decimalNumber);
            }

            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return decimal.TryParse(text, DecimalStyles, CultureInfo.InvariantCulture, out var decimalText)
            ? ToInt32(decimalText)
            : null;
    }

    public static string? TryGetString(JsonElement value)
    {
        var result = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(result) ? null : result.Trim();
    }

    private static bool? TryParseBool(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (bool.TryParse(text, out var boolean))
        {
            return boolean;
        }

        return decimal.TryParse(text, DecimalStyles, CultureInfo.InvariantCulture, out var numeric)
            ? numeric != 0m
            : null;
    }

    private static int? ToInt32(decimal value)
    {
        if (value != decimal.Truncate(value) || value < int.MinValue || value > int.MaxValue)
        {
            return null;
        }

        return (int)value;
    }
}

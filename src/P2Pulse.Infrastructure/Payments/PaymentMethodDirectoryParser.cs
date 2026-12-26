using System.Text.Json;

namespace P2Pulse.Infrastructure.Payments;

/// <summary>Разбирает публичные ответы справочников платежных методов бирж.</summary>
public static class PaymentMethodDirectoryParser
{
    private const int MaxRawCodeLength = 128;
    private const int MaxRawNameLength = 256;

    public static IReadOnlyList<PaymentMethodDirectoryEntry> Parse(string exchangeName, string json)
    {
        if (string.IsNullOrWhiteSpace(exchangeName))
        {
            throw new ArgumentException("Exchange must not be empty.", nameof(exchangeName));
        }

        return exchangeName.Trim().ToUpperInvariant() switch
        {
            "BYBIT" => ParseBybit(json),
            "OKX" => ParseOkx(json),
            "HTX" => ParseHtx(json),
            "MEXC" => ParseMexc(json),
            _ => throw new NotSupportedException(
                $"Payment method directory parser is not implemented for exchange '{exchangeName}'."),
        };
    }

    public static IReadOnlyList<PaymentMethodDirectoryEntry> ParseBybit(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var returnCode = ReadRequiredInt(root, "ret_code", "Bybit");
        if (returnCode != 0)
        {
            throw new InvalidDataException($"Bybit payment directory returned ret_code={returnCode}.");
        }

        var result = GetRequiredObject(root, "result", "Bybit");
        if (!result.TryGetProperty("paymentConfigVo", out var items)
            || items.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        return ReadEntries(items, "Bybit", static item => (
            ReadScalar(item, "paymentType"),
            ReadScalar(item, "paymentName")));
    }

    public static IReadOnlyList<PaymentMethodDirectoryEntry> ParseOkx(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var code = ReadRequiredInt(root, "code", "OKX");
        if (code != 0)
        {
            throw new InvalidDataException($"OKX payment directory returned code={code}.");
        }

        var data = GetRequiredArray(root, "data", "OKX");
        return ReadEntries(data, "OKX", static item => (
            ReadScalar(item, "paymentMethod"),
            ReadScalar(item, "paymentMethodDescription")));
    }

    public static IReadOnlyList<PaymentMethodDirectoryEntry> ParseHtx(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var code = ReadRequiredInt(root, "code", "HTX");
        if (code != 200 || (root.TryGetProperty("success", out var success)
                           && success.ValueKind == JsonValueKind.False))
        {
            throw new InvalidDataException($"HTX payment directory rejected the request: code={code}.");
        }

        var data = GetRequiredObject(root, "data", "HTX");
        JsonElement items;
        if (data.TryGetProperty("payMethods", out items))
        {
            // Формат, указанный в описании задачи.
        }
        else if (data.TryGetProperty("payMethod", out items))
        {
            // Реальный ответ /-/x/otc/v1/data/config-list?type=pay.
        }
        else
        {
            throw new InvalidDataException("HTX payment directory has neither data.payMethods nor data.payMethod.");
        }

        return ReadEntries(items, "HTX", static item => (
            ReadScalar(item, "payMethodId"),
            ReadScalar(item, "name")));
    }

    public static IReadOnlyList<PaymentMethodDirectoryEntry> ParseMexc(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var code = ReadRequiredInt(root, "code", "MEXC");
        if (code is not (0 or 200))
        {
            throw new InvalidDataException($"MEXC payment directory returned code={code}.");
        }

        var data = GetRequiredArray(root, "data", "MEXC");
        return ReadEntries(data, "MEXC", static item => (
            ReadScalar(item, "id"),
            ReadScalar(item, "name") ?? ReadScalar(item, "nameEn") ?? ReadScalar(item, "nameCn")));
    }

    private static IReadOnlyList<PaymentMethodDirectoryEntry> ReadEntries(
        JsonElement array,
        string exchange,
        Func<JsonElement, (string? RawCode, string? RawName)> selector)
    {
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"{exchange} payment directory items must be a JSON array.");
        }

        var entries = new List<PaymentMethodDirectoryEntry>(array.GetArrayLength());
        var indexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var (rawCode, rawName) = selector(item);
            if (string.IsNullOrWhiteSpace(rawCode))
            {
                continue;
            }

            var code = Truncate(rawCode.Trim(), MaxRawCodeLength);
            var name = string.IsNullOrWhiteSpace(rawName)
                ? null
                : Truncate(rawName.Trim(), MaxRawNameLength);
            if (indexes.TryGetValue(code, out var index))
            {
                var existing = entries[index];
                if (existing.RawName is null && name is not null)
                {
                    entries[index] = existing with { RawName = name };
                }

                continue;
            }

            indexes.Add(code, entries.Count);
            entries.Add(new PaymentMethodDirectoryEntry(code, name));
        }

        return entries;
    }

    private static string? ReadScalar(JsonElement item, string propertyName)
    {
        if (!item.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        var scalar = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
        return string.IsNullOrWhiteSpace(scalar) ? null : scalar.Trim();
    }

    private static int ReadRequiredInt(JsonElement parent, string propertyName, string exchange)
    {
        var scalar = ReadScalar(parent, propertyName)
            ?? throw new InvalidDataException($"{exchange} payment directory has no '{propertyName}'.");
        if (!int.TryParse(scalar, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            throw new InvalidDataException(
                $"{exchange} payment directory has invalid '{propertyName}': '{scalar}'.");
        }

        return value;
    }

    private static JsonElement GetRequiredObject(JsonElement parent, string propertyName, string exchange)
    {
        if (!parent.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{exchange} payment directory has no '{propertyName}' object.");
        }

        return value;
    }

    private static JsonElement GetRequiredArray(JsonElement parent, string propertyName, string exchange)
    {
        if (!parent.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"{exchange} payment directory has no '{propertyName}' array.");
        }

        return value;
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

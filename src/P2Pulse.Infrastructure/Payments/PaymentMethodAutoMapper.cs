namespace P2Pulse.Infrastructure.Payments;

/// <summary>Адаптер между строкой справочника и чистым генератором canonical_code.</summary>
public static class PaymentMethodAutoMapper
{
    private const int MaxExchangeLength = 32;
    private const int MaxRawCodeLength = 128;
    private const int MaxRawNameLength = 256;

    public static PaymentMethodMapping FromDirectoryEntry(string exchange, PaymentMethodDirectoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var exchangeName = Truncate(exchange.Trim(), MaxExchangeLength);
        var rawCode = Truncate(entry.RawCode.Trim(), MaxRawCodeLength);
        if (exchangeName.Length == 0)
        {
            throw new ArgumentException("Exchange must not be empty.", nameof(exchange));
        }

        if (rawCode.Length == 0)
        {
            throw new ArgumentException("Raw payment method code must not be empty.", nameof(entry));
        }

        var rawName = string.IsNullOrWhiteSpace(entry.RawName)
            ? null
            : Truncate(entry.RawName.Trim(), MaxRawNameLength);
        var generated = CanonicalPaymentCodeBuilder.Build(exchangeName, rawCode, rawName);
        return new PaymentMethodMapping(
            exchangeName,
            rawCode,
            rawName,
            generated.Code,
            generated.IsMapped);
    }

    public static bool TryGetCanonicalCode(string? rawName, out string canonicalCode)
    {
        return CanonicalPaymentCodeBuilder.TryGetSynonym(rawName, out canonicalCode);
    }

    public static string BuildTemporaryCanonicalCode(string exchange, string rawCode)
    {
        return CanonicalPaymentCodeBuilder.BuildTechnicalCode(exchange, rawCode);
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

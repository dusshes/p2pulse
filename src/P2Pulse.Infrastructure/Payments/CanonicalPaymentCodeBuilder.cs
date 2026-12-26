using System.Text;

namespace P2Pulse.Infrastructure.Payments;

/// <summary>Результат генерации канонического кода.</summary>
public readonly record struct CanonicalPaymentCode(string Code, bool IsMapped);

/// <summary>
/// Чистый хелпер генерации canonical_code: сквозной синоним → UPPER_SNAKE_CASE
/// из raw_name → технический {EXCHANGE}_{RAW_CODE}.
/// </summary>
public static class CanonicalPaymentCodeBuilder
{
    public const int MaxCodeLength = 64;

    private static readonly (string Fragment, string CanonicalCode)[] SynonymRules =
    [
        ("Bank Transfer", "BANK_TRANSFER"),
        ("Banks transfer", "BANK_TRANSFER"),
        ("Bank Account", "BANK_TRANSFER"),
        ("Chuyển khoản ngân hàng", "BANK_TRANSFER"),
        ("Vietcombank", "VIETCOMBANK"),
        ("VCB", "VIETCOMBANK"),
        ("Techcombank", "TECHCOMBANK"),
        ("TCB", "TECHCOMBANK"),
        ("MB Bank", "MB_BANK"),
        ("MB – NH Quân đội", "MB_BANK"),
        ("MBBank", "MB_BANK"),
        ("VIB", "VIB"),
        ("ACB", "ACB"),
        ("BIDV", "BIDV"),
        ("Vietinbank", "VIETINBANK"),
        ("VietinBank", "VIETINBANK"),
        ("MoMo", "MOMO"),
        ("ZaloPay", "ZALOPAY"),
        ("ViettelPay", "VIETTEL_PAY"),
        ("Viettel Money", "VIETTEL_PAY"),
    ];

    private static readonly (string Fragment, string CanonicalCode)[] NormalizedSynonymRules =
        SynonymRules
            .Select(static rule => (NormalizeForMatch(rule.Fragment), rule.CanonicalCode))
            .ToArray();

    public static CanonicalPaymentCode Build(string exchange, string rawCode, string? rawName)
    {
        if (string.IsNullOrWhiteSpace(exchange))
        {
            throw new ArgumentException("Exchange must not be empty.", nameof(exchange));
        }

        if (string.IsNullOrWhiteSpace(rawCode))
        {
            throw new ArgumentException("Raw payment method code must not be empty.", nameof(rawCode));
        }

        if (TryGetSynonym(rawName, out var mappedCode))
        {
            return new CanonicalPaymentCode(mappedCode, true);
        }

        if (!string.IsNullOrWhiteSpace(rawName))
        {
            var fromName = BuildFromName(rawName);
            if (fromName.Length > 0)
            {
                return new CanonicalPaymentCode(fromName, false);
            }
        }

        return new CanonicalPaymentCode(BuildTechnicalCode(exchange, rawCode), false);
    }

    /// <summary>Проверяет сквозные синонимы по raw_name (регистронезависимая подстрока).</summary>
    public static bool TryGetSynonym(string? rawName, out string canonicalCode)
    {
        canonicalCode = string.Empty;
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return false;
        }

        var normalizedName = NormalizeForMatch(rawName);
        foreach (var (fragment, code) in NormalizedSynonymRules)
        {
            if (normalizedName.Contains(fragment, StringComparison.Ordinal))
            {
                canonicalCode = code;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Преобразует raw_name в UPPER_SNAKE_CASE: скобки/спецсимволы удаляются,
    /// пробелы/дефисы/тире становятся разделителями, повторы схлопываются.
    /// </summary>
    public static string BuildFromName(string rawName)
    {
        ArgumentNullException.ThrowIfNull(rawName);

        var normalized = rawName.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(Math.Min(normalized.Length, MaxCodeLength + 1));
        var separatorPending = false;
        foreach (var character in normalized)
        {
            if (char.IsLetterOrDigit(character))
            {
                if (separatorPending && builder.Length > 0)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToUpperInvariant(character));
                separatorPending = false;
            }
            else if (character == '_'
                     || char.IsWhiteSpace(character)
                     || character is '-' or '–' or '—' or '−' or '(' or ')' or '[' or ']' or '{' or '}')
            {
                separatorPending = true;
            }
            // Остальные спецсимволы удаляются без добавления разделителя.
        }

        var result = builder.ToString().Trim('_');
        if (result.Length > MaxCodeLength)
        {
            result = result[..MaxCodeLength].TrimEnd('_');
        }

        return result;
    }

    public static string BuildTechnicalCode(string exchange, string rawCode)
    {
        var technicalCode =
            $"{exchange.Trim().ToUpperInvariant()}_{rawCode.Trim().ToUpperInvariant()}";
        return technicalCode.Length <= MaxCodeLength
            ? technicalCode
            : technicalCode[..MaxCodeLength].TrimEnd('_');
    }

    private static string NormalizeForMatch(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (char.IsWhiteSpace(character))
            {
                continue;
            }

            var normalizedCharacter = character switch
            {
                '–' or '—' or '−' => '-',
                _ => character,
            };
            builder.Append(char.ToUpperInvariant(normalizedCharacter));
        }

        return builder.ToString();
    }
}

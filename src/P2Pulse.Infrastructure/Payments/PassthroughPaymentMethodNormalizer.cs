using P2Pulse.Core.Abstractions;

namespace P2Pulse.Infrastructure.Payments;

/// <summary>Нормализатор-заглушка для режима без PostgreSQL: возвращает исходные коды.</summary>
public sealed class PassthroughPaymentMethodNormalizer : IPaymentMethodNormalizer
{
    public ValueTask<IReadOnlyList<string>> NormalizeAsync(
        string exchange,
        IEnumerable<string> rawMethodIds,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentNullException.ThrowIfNull(rawMethodIds);

        IReadOnlyList<string> normalized = rawMethodIds
            .Where(static methodId => !string.IsNullOrWhiteSpace(methodId))
            .Select(static methodId => methodId.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return ValueTask.FromResult(normalized);
    }
}

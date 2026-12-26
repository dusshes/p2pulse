namespace P2Pulse.Core.Abstractions;

/// <summary>Приводит идентификаторы способов оплаты биржи к каноническим кодам.</summary>
public interface IPaymentMethodNormalizer
{
    ValueTask<IReadOnlyList<string>> NormalizeAsync(
        string exchange,
        IEnumerable<string> rawMethodIds,
        CancellationToken ct = default);
}

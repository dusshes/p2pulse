namespace P2Pulse.Core.Models;

/// <summary>
/// Снимок одной стороны P2P-стакана для одной пары и площадки.
/// </summary>
public sealed record OrderBookSnapshot
{
    public required string Exchange { get; init; }

    public required string TokenId { get; init; }

    public required string CurrencyId { get; init; }

    public required P2PSide Side { get; init; }

    /// <summary>Момент получения и нормализации ответа, всегда в UTC.</summary>
    public required DateTimeOffset CollectedAt { get; init; }

    /// <summary>
    /// Лучшая цена в стакане: максимальная для Buy и минимальная для Sell.
    /// Для пустого стакана значение отсутствует.
    /// </summary>
    public decimal? BestPrice => Orders.Count == 0
        ? null
        : Side == P2PSide.Buy
            ? Orders.Max(static order => order.Price)
            : Orders.Min(static order => order.Price);

    public int OrderCount => Orders.Count;

    public required IReadOnlyList<P2POrder> Orders { get; init; }
}

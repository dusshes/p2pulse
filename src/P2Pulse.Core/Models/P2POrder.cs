namespace P2Pulse.Core.Models;

/// <summary>
/// Нормализованное объявление из P2P-стакана, не зависящее от формата конкретной биржи.
/// </summary>
public sealed record P2POrder
{
    /// <summary>Идентификатор объявления на бирже.</summary>
    public required string Id { get; init; }

    /// <summary>Идентификатор мерчанта на бирже (Bybit: userId).</summary>
    public required string MerchantId { get; init; }

    /// <summary>Никнейм мерчанта.</summary>
    public required string MerchantName { get; init; }

    /// <summary>Цена за единицу токена в фиатной валюте.</summary>
    public required decimal Price { get; init; }

    /// <summary>Доступный для сделки объём токена.</summary>
    public required decimal AvailableQuantity { get; init; }

    /// <summary>Минимальная сумма сделки в фиатной валюте.</summary>
    public required decimal MinAmount { get; init; }

    /// <summary>Максимальная сумма сделки в фиатной валюте.</summary>
    public required decimal MaxAmount { get; init; }

    /// <summary>Идентификаторы способов оплаты, например "65" или "377".</summary>
    public required IReadOnlyList<string> PaymentMethodIds { get; init; }

    /// <summary>Количество недавних сделок мерчанта (Bybit: recentOrderNum).</summary>
    public required int TradeCount { get; init; }

    /// <summary>Процент выполнения заказов в диапазоне 0–100 (Bybit: recentExecuteRate).</summary>
    public required decimal CompletionRate { get; init; }
}

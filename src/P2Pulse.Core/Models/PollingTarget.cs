namespace P2Pulse.Core.Models;

/// <summary>
/// Одна отслеживаемая сторона стакана: биржа, пара, сторона и размер страницы.
/// </summary>
public sealed class PollingTarget
{
    public string Exchange { get; init; } = string.Empty;

    public string TokenId { get; init; } = string.Empty;

    public string CurrencyId { get; init; } = string.Empty;

    /// <summary>0 — Buy, 1 — Sell.</summary>
    public P2PSide Side { get; init; } = P2PSide.Buy;

    public int PageSize { get; init; } = 10;
}

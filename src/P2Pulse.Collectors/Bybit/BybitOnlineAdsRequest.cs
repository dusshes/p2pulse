using System.Text.Json.Serialization;

namespace P2Pulse.Collectors.Bybit;

/// <summary>
/// Публичный запрос, который отправляет P2P-страница Bybit. Поля authMaker/canTrade
/// описывают гостевой сценарий; авторизация и API-ключи не используются.
/// </summary>
internal sealed record BybitOnlineAdsRequest(
    [property: JsonPropertyName("userId")] string UserId,
    [property: JsonPropertyName("tokenId")] string TokenId,
    [property: JsonPropertyName("currencyId")] string CurrencyId,
    [property: JsonPropertyName("payment")] IReadOnlyList<string> Payment,
    [property: JsonPropertyName("side")] string Side,
    [property: JsonPropertyName("size")] string Size,
    [property: JsonPropertyName("page")] string Page,
    [property: JsonPropertyName("amount")] string Amount,
    [property: JsonPropertyName("authMaker")] bool AuthMaker,
    [property: JsonPropertyName("canTrade")] bool CanTrade);

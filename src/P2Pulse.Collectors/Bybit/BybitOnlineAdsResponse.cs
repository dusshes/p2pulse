using System.Text.Json;
using System.Text.Json.Serialization;
using P2Pulse.Collectors.Serialization;

namespace P2Pulse.Collectors.Bybit;

internal sealed class BybitOnlineAdsResponse
{
    [JsonPropertyName("ret_code")]
    public int ReturnCode { get; init; }

    [JsonPropertyName("ret_msg")]
    public string? ReturnMessage { get; init; }

    [JsonPropertyName("result")]
    public BybitOnlineAdsResult? Result { get; init; }
}

internal sealed class BybitOnlineAdsResult
{
    [JsonPropertyName("count")]
    public int Count { get; init; }

    [JsonPropertyName("items")]
    public IReadOnlyList<BybitOnlineAd>? Items { get; init; }
}

internal sealed class BybitOnlineAd
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("userId")]
    public string? UserId { get; init; }

    [JsonPropertyName("nickName")]
    public string? NickName { get; init; }

    [JsonPropertyName("price")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Price { get; init; }

    [JsonPropertyName("lastQuantity")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal LastQuantity { get; init; }

    [JsonPropertyName("minAmount")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal MinAmount { get; init; }

    [JsonPropertyName("maxAmount")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal MaxAmount { get; init; }

    [JsonPropertyName("payments")]
    public IReadOnlyList<string>? Payments { get; init; }

    [JsonPropertyName("recentOrderNum")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int RecentOrderNum { get; init; }

    [JsonPropertyName("recentExecuteRate")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal RecentExecuteRate { get; init; }

    [JsonPropertyName("authStatus")]
    public JsonElement AuthStatus { get; init; }

    [JsonPropertyName("isBA")]
    public JsonElement IsBusinessAccount { get; init; }

    [JsonPropertyName("isOnline")]
    public JsonElement IsOnline { get; init; }

    [JsonPropertyName("avgReleaseTime")]
    public JsonElement AvgReleaseTime { get; init; }
}

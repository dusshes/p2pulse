using System.Text.Json;
using System.Text.Json.Serialization;
using P2Pulse.Collectors.Serialization;

namespace P2Pulse.Collectors.Htx;

internal sealed class HtxTradeMarketResponse
{
    [JsonPropertyName("code")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int Code { get; init; }

    [JsonPropertyName("success")]
    public bool? Success { get; init; }

    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("data")]
    public IReadOnlyList<HtxAd>? Data { get; init; }

    [JsonPropertyName("pageSize")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int PageSize { get; init; }

    [JsonPropertyName("totalPage")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int TotalPage { get; init; }

    [JsonPropertyName("currPage")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int CurrPage { get; init; }
}

internal sealed class HtxAd
{
    [JsonPropertyName("id")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? Id { get; init; }

    [JsonPropertyName("uid")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? Uid { get; init; }

    [JsonPropertyName("userName")]
    public string? UserName { get; init; }

    [JsonPropertyName("price")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Price { get; init; }

    [JsonPropertyName("tradeCount")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal TradeCount { get; init; }

    [JsonPropertyName("minTradeLimit")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal MinTradeLimit { get; init; }

    [JsonPropertyName("maxTradeLimit")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal MaxTradeLimit { get; init; }

    [JsonPropertyName("payMethods")]
    public IReadOnlyList<HtxPayMethod>? PayMethods { get; init; }

    [JsonPropertyName("payMethod")]
    public string? PayMethod { get; init; }

    [JsonPropertyName("orderCompleteRate")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal OrderCompleteRate { get; init; }

    [JsonPropertyName("tradeMonthTimes")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int TradeMonthTimes { get; init; }

    [JsonPropertyName("merchantLevel")]
    public JsonElement MerchantLevel { get; init; }

    [JsonPropertyName("isVip")]
    public JsonElement IsVip { get; init; }

    [JsonPropertyName("isOnline")]
    public JsonElement IsOnline { get; init; }

    [JsonPropertyName("online")]
    public JsonElement Online { get; init; }

    [JsonPropertyName("avgPayTime")]
    public JsonElement AvgPayTime { get; init; }

    [JsonPropertyName("payTime")]
    public JsonElement PayTime { get; init; }
}

internal sealed class HtxPayMethod
{
    [JsonPropertyName("payMethodId")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? PayMethodId { get; init; }
}

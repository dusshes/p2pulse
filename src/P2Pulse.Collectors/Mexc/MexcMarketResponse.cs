using System.Text.Json;
using System.Text.Json.Serialization;
using P2Pulse.Collectors.Serialization;

namespace P2Pulse.Collectors.Mexc;

internal sealed class MexcMarketResponse
{
    [JsonPropertyName("code")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int Code { get; init; }

    [JsonPropertyName("msg")]
    public string? Message { get; init; }

    [JsonPropertyName("data")]
    public IReadOnlyList<MexcAd>? Data { get; init; }
}

internal sealed class MexcAd
{
    [JsonPropertyName("id")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? Id { get; init; }

    [JsonPropertyName("merchantId")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? MerchantId { get; init; }

    [JsonPropertyName("merchantName")]
    public string? MerchantName { get; init; }

    [JsonPropertyName("merchant")]
    public MexcMerchant? Merchant { get; init; }

    [JsonPropertyName("merchantStatistics")]
    public MexcMerchantStatistics? MerchantStatistics { get; init; }

    [JsonPropertyName("price")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Price { get; init; }

    [JsonPropertyName("availableQuantity")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal AvailableQuantity { get; init; }

    [JsonPropertyName("minTradeLimit")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal MinTradeLimit { get; init; }

    [JsonPropertyName("maxTradeLimit")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal MaxTradeLimit { get; init; }

    [JsonPropertyName("payMethod")]
    public JsonElement PayMethod { get; init; }

    [JsonPropertyName("orderCount")]
    [JsonConverter(typeof(FlexibleNullableInt32JsonConverter))]
    public int? OrderCount { get; init; }

    [JsonPropertyName("completionRate")]
    [JsonConverter(typeof(FlexibleNullableDecimalJsonConverter))]
    public decimal? CompletionRate { get; init; }

    [JsonPropertyName("orderTag")]
    public MexcOrderTag? OrderTag { get; init; }

    [JsonPropertyName("merchantType")]
    public JsonElement MerchantType { get; init; }

    [JsonPropertyName("isVerified")]
    public JsonElement IsVerified { get; init; }

    [JsonPropertyName("isOnline")]
    public JsonElement IsOnline { get; init; }

    [JsonPropertyName("avgReleaseTime")]
    public JsonElement AvgReleaseTime { get; init; }
}

internal sealed class MexcMerchant
{
    [JsonPropertyName("memberId")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? MemberId { get; init; }

    [JsonPropertyName("imId")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? ImId { get; init; }

    [JsonPropertyName("nickName")]
    public string? NickName { get; init; }

    [JsonPropertyName("merchantType")]
    public JsonElement MerchantType { get; init; }

    [JsonPropertyName("isVerified")]
    public JsonElement IsVerified { get; init; }

    [JsonPropertyName("isOnline")]
    public JsonElement IsOnline { get; init; }

    [JsonPropertyName("avgReleaseTime")]
    public JsonElement AvgReleaseTime { get; init; }
}

internal sealed class MexcMerchantStatistics
{
    [JsonPropertyName("doneLastMonthCount")]
    [JsonConverter(typeof(FlexibleNullableInt32JsonConverter))]
    public int? DoneLastMonthCount { get; init; }

    [JsonPropertyName("thirtyDayCompletionRate")]
    [JsonConverter(typeof(FlexibleNullableDecimalJsonConverter))]
    public decimal? ThirtyDayCompletionRate { get; init; }
}

internal sealed class MexcOrderTag
{
    [JsonPropertyName("i18nKey")]
    public string? I18nKey { get; init; }

    [JsonPropertyName("tagName")]
    public string? TagName { get; init; }
}

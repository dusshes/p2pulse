using System.Text.Json;
using System.Text.Json.Serialization;
using P2Pulse.Collectors.Serialization;

namespace P2Pulse.Collectors.Okx;

internal sealed class OkxBooksResponse
{
    [JsonPropertyName("code")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int Code { get; init; }

    [JsonPropertyName("msg")]
    public string? Message { get; init; }

    [JsonPropertyName("data")]
    public OkxBooksData? Data { get; init; }
}

internal sealed class OkxBooksData
{
    [JsonPropertyName("buy")]
    public IReadOnlyList<OkxAd>? Buy { get; init; }

    [JsonPropertyName("sell")]
    public IReadOnlyList<OkxAd>? Sell { get; init; }
}

internal sealed class OkxAd
{
    [JsonPropertyName("id")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? Id { get; init; }

    [JsonPropertyName("publicUserId")]
    [JsonConverter(typeof(FlexibleStringJsonConverter))]
    public string? PublicUserId { get; init; }

    [JsonPropertyName("nickName")]
    public string? NickName { get; init; }

    [JsonPropertyName("price")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Price { get; init; }

    [JsonPropertyName("availableAmount")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal AvailableAmount { get; init; }

    [JsonPropertyName("quoteMinAmountPerOrder")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal QuoteMinAmountPerOrder { get; init; }

    [JsonPropertyName("quoteMaxAmountPerOrder")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal QuoteMaxAmountPerOrder { get; init; }

    [JsonPropertyName("paymentMethods")]
    public IReadOnlyList<string>? PaymentMethods { get; init; }

    [JsonPropertyName("completedOrderQuantity")]
    [JsonConverter(typeof(FlexibleInt32JsonConverter))]
    public int CompletedOrderQuantity { get; init; }

    [JsonPropertyName("completedRate")]
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal CompletedRate { get; init; }

    [JsonPropertyName("userType")]
    public JsonElement UserType { get; init; }

    [JsonPropertyName("isOnline")]
    public JsonElement IsOnline { get; init; }

    [JsonPropertyName("avgReleaseTime")]
    public JsonElement AvgReleaseTime { get; init; }
}

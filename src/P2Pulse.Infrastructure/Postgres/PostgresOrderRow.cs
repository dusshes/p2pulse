using System.Text.Json.Serialization;

namespace P2Pulse.Infrastructure.Postgres;

/// <summary>Строка входного JSON для jsonb_to_recordset в bulk-upsert.</summary>
internal sealed class PostgresOrderRow
{
    [JsonPropertyName("external_order_id")]
    public required string ExternalOrderId { get; init; }

    [JsonPropertyName("merchant_id")]
    public required string MerchantId { get; init; }

    [JsonPropertyName("merchant_name")]
    public required string MerchantName { get; init; }

    [JsonPropertyName("price")]
    public required decimal Price { get; init; }

    [JsonPropertyName("available_amount")]
    public required decimal AvailableAmount { get; init; }

    [JsonPropertyName("min_limit")]
    public required decimal MinLimit { get; init; }

    [JsonPropertyName("max_limit")]
    public required decimal MaxLimit { get; init; }

    [JsonPropertyName("payment_methods")]
    public required string[] PaymentMethods { get; init; }

    [JsonPropertyName("orders_count")]
    public required int OrdersCount { get; init; }

    [JsonPropertyName("completion_rate")]
    public required decimal CompletionRate { get; init; }

    [JsonPropertyName("is_verified")]
    public required bool IsVerified { get; init; }

    [JsonPropertyName("is_online")]
    public required bool IsOnline { get; init; }

    [JsonPropertyName("avg_release_time_minutes")]
    public required decimal? AvgReleaseTimeMinutes { get; init; }
}

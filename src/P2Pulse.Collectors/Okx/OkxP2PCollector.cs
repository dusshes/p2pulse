using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using P2Pulse.Collectors.Serialization;
using P2Pulse.Collectors.Shared;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;

namespace P2Pulse.Collectors.Okx;

/// <summary>
/// Публичный P2P-стакан OKX. Внутренний Buy соответствует OKX side=buy,
/// внутренний Sell — OKX side=sell.
/// </summary>
public sealed class OkxP2PCollector(
    IHttpClientFactory httpClientFactory,
    ILogger<OkxP2PCollector> logger) : IP2PCollector
{
    public const string ExchangeKey = "OKX";

    private const int MaxPageSize = 300;
    private const int ErrorBodyPreviewLength = 512;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    public string ExchangeName => ExchangeKey;

    public async Task<P2PCollectionResult> CollectAsync(
        ExchangeConfig exchange,
        PollingTarget target,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(exchange);
        ArgumentNullException.ThrowIfNull(target);

        if (!string.Equals(exchange.Name, ExchangeKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"This collector handles '{ExchangeKey}', not '{exchange.Name}'.",
                nameof(exchange));
        }

        if (!Enum.IsDefined(target.Side))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target.Side, "Side must be 0 (Buy) or 1 (Sell).");
        }

        if (target.PageSize is < 1 or > MaxPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(target),
                target.PageSize,
                $"PageSize must be between 1 and {MaxPageSize}.");
        }

        if (string.IsNullOrWhiteSpace(target.TokenId) || string.IsNullOrWhiteSpace(target.CurrencyId))
        {
            throw new ArgumentException("TokenId and CurrencyId must not be empty.", nameof(target));
        }

        var tokenId = target.TokenId.Trim().ToUpperInvariant();
        var currencyId = target.CurrencyId.Trim().ToUpperInvariant();
        var okxSide = target.Side == P2PSide.Buy ? "buy" : "sell";
        var query = CollectorUri.Query(
            ("quoteCurrency", currencyId),
            ("baseCurrency", tokenId),
            ("side", okxSide),
            ("paymentMethod", "all"),
            ("userType", "all"),
            ("showTrade", "false"),
            ("showFollow", "false"),
            ("showAlreadyTraded", "false"),
            ("isAbleFilter", "false"));
        var requestUri = CollectorUri.Build(exchange, query, ExchangeKey);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };

        var client = httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(ExchangeKey));
        logger.LogDebug(
            "GET {RequestUri} ({BaseCurrency}/{QuoteCurrency}, internal side {Side}, OKX side {OkxSide}).",
            requestUri,
            tokenId,
            currencyId,
            (int)target.Side,
            okxSide);

        using var response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var statusCode = (int)response.StatusCode;

        if (!response.IsSuccessStatusCode)
        {
            throw new P2PCollectorException(
                $"OKX P2P returned HTTP {statusCode} ({response.ReasonPhrase}). " +
                $"Response: {Truncate(responseBody, ErrorBodyPreviewLength)}",
                statusCode);
        }

        OkxBooksResponse? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<OkxBooksResponse>(responseBody, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new P2PCollectorException(
                $"OKX P2P returned malformed JSON (HTTP {statusCode}).",
                statusCode,
                exception);
        }

        if (envelope is null)
        {
            throw new P2PCollectorException(
                $"OKX P2P returned an empty JSON document (HTTP {statusCode}).",
                statusCode);
        }

        if (envelope.Code != 0)
        {
            throw new P2PCollectorException(
                $"OKX P2P rejected the request: code={envelope.Code}, msg={envelope.Message ?? "<null>"}.",
                statusCode);
        }

        var data = envelope.Data
            ?? throw new P2PCollectorException(
                $"OKX P2P response does not contain 'data' (HTTP {statusCode}).",
                statusCode);
        var ads = (okxSide == "buy" ? data.Buy : data.Sell)
            ?? throw new P2PCollectorException(
                $"OKX P2P response does not contain 'data.{okxSide}' (HTTP {statusCode}).",
                statusCode);

        var orders = new List<P2POrder>(Math.Min(ads.Count, target.PageSize));
        for (var index = 0; index < ads.Count && orders.Count < target.PageSize; index++)
        {
            try
            {
                orders.Add(Map(ads[index]));
            }
            catch (JsonException exception)
            {
                throw new P2PCollectorException(
                    $"OKX P2P returned an invalid ad at index {index}: {exception.Message}",
                    statusCode,
                    exception);
            }
        }

        logger.LogDebug(
            "OKX returned {OrderCount} ads for {BaseCurrency}/{QuoteCurrency}, OKX side {OkxSide}.",
            orders.Count,
            tokenId,
            currencyId,
            okxSide);

        return new P2PCollectionResult
        {
            HttpStatusCode = statusCode,
            Orders = orders,
        };
    }

    private static P2POrder Map(OkxAd ad)
    {
        if (string.IsNullOrWhiteSpace(ad.Id))
        {
            throw new JsonException("Ad id is missing.");
        }

        if (string.IsNullOrWhiteSpace(ad.PublicUserId))
        {
            throw new JsonException("Merchant public user id is missing.");
        }

        if (string.IsNullOrWhiteSpace(ad.NickName))
        {
            throw new JsonException("Merchant nickname is missing.");
        }

        if (ad.Price <= 0)
        {
            throw new JsonException("Price must be positive.");
        }

        if (ad.AvailableAmount < 0
            || ad.QuoteMinAmountPerOrder < 0
            || ad.QuoteMaxAmountPerOrder <= 0
            || ad.QuoteMinAmountPerOrder > ad.QuoteMaxAmountPerOrder)
        {
            throw new JsonException(
                $"Invalid amount/limits (availableAmount={ad.AvailableAmount}, " +
                $"min={ad.QuoteMinAmountPerOrder}, max={ad.QuoteMaxAmountPerOrder}).");
        }

        if (ad.CompletedOrderQuantity < 0)
        {
            throw new JsonException("Completed order count must not be negative.");
        }

        if (ad.CompletedRate is < 0 or > 1)
        {
            throw new JsonException(
                $"completedRate must be a fraction between 0 and 1; got {ad.CompletedRate}.");
        }

        var avgReleaseTimeSeconds = OptionalJson.TryGetDecimal(ad.AvgReleaseTime);
        return new P2POrder
        {
            Id = ad.Id,
            MerchantId = ad.PublicUserId,
            MerchantName = ad.NickName,
            Price = ad.Price,
            AvailableQuantity = ad.AvailableAmount,
            MinAmount = ad.QuoteMinAmountPerOrder,
            MaxAmount = ad.QuoteMaxAmountPerOrder,
            PaymentMethodIds = ad.PaymentMethods is null
                ? Array.Empty<string>()
                : ad.PaymentMethods.Where(static id => !string.IsNullOrWhiteSpace(id)).ToArray(),
            TradeCount = ad.CompletedOrderQuantity,
            CompletionRate = ad.CompletedRate * 100m,
            IsVerified = string.Equals(
                OptionalJson.TryGetString(ad.UserType),
                "certified",
                StringComparison.OrdinalIgnoreCase),
            IsOnline = OptionalJson.TryGetBool(ad.IsOnline) == true,
            AvgReleaseTimeMinutes = avgReleaseTimeSeconds is > 0m
                ? Math.Round(avgReleaseTimeSeconds.Value / 60m, 2)
                : null,
        };
    }

    private static string Truncate(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : normalized[..maxLength] + "...";
    }
}

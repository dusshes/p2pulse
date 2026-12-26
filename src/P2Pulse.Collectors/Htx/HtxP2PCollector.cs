using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using P2Pulse.Collectors.Serialization;
using P2Pulse.Collectors.Shared;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;

namespace P2Pulse.Collectors.Htx;

/// <summary>
/// Публичный P2P-стакан HTX. Внутренний Buy соответствует tradeType=buy,
/// внутренний Sell — tradeType=sell.
/// </summary>
public sealed class HtxP2PCollector(
    IHttpClientFactory httpClientFactory,
    ILogger<HtxP2PCollector> logger) : IP2PCollector
{
    public const string ExchangeKey = "HTX";

    private const int MaxPageSize = 300;
    private const int ErrorBodyPreviewLength = 512;

    private static readonly IReadOnlyDictionary<string, int> CoinIds =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["USDT"] = 2,
            ["BTC"] = 1,
            ["ETH"] = 3,
        };

    // VND проверен живым API 25.12.2026: currency=5 — это рынок USDT/VND,
    // currency=45 отдаёт другой фиатный рынок. Остальные ID — из исходного словаря.
    private static readonly IReadOnlyDictionary<string, int> CurrencyIds =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["USD"] = 2,
            ["RUB"] = 11,
            ["EUR"] = 14,
            ["VND"] = 5,
            ["KZT"] = 57,
            ["UAH"] = 41,
        };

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

        var tokenId = target.TokenId.Trim().ToUpperInvariant();
        var currencyId = target.CurrencyId.Trim().ToUpperInvariant();
        if (!CoinIds.TryGetValue(tokenId, out var coinId))
        {
            throw new P2PCollectorException($"HTX coin ID is not mapped for token '{tokenId}'.");
        }

        if (!CurrencyIds.TryGetValue(currencyId, out var currencyNumId))
        {
            throw new P2PCollectorException($"HTX currency ID is not mapped for currency '{currencyId}'.");
        }

        var tradeType = target.Side == P2PSide.Buy ? "buy" : "sell";
        var client = httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(ExchangeKey));
        var orders = new List<P2POrder>(target.PageSize);
        var page = 1;
        var totalPage = 1;
        var maxPages = (MaxPageSize + 9) / 10;
        var pagesFetched = 0;
        var statusCode = 200;

        // HTX отдаёт страницу фиксированного размера (сейчас 10 объявлений), поэтому
        // для PageSize > 10 последовательно читаем страницы, пока не наберём глубину.
        while (page <= totalPage && page <= maxPages && orders.Count < target.PageSize)
        {
            var pageResult = await FetchPageAsync(
                    client,
                    exchange,
                    coinId,
                    currencyNumId,
                    tradeType,
                    tokenId,
                    currencyId,
                    page,
                    cancellationToken)
                .ConfigureAwait(false);
            var envelope = pageResult.Envelope;
            statusCode = pageResult.StatusCode;
            pagesFetched++;

            if (page == 1)
            {
                var apiPageSize = envelope.PageSize > 0 ? envelope.PageSize : 10;
                maxPages = Math.Min(
                    (MaxPageSize + apiPageSize - 1) / apiPageSize,
                    Math.Max(1, (target.PageSize + apiPageSize - 1) / apiPageSize));
                totalPage = Math.Min(envelope.TotalPage > 0 ? envelope.TotalPage : 1, maxPages);
            }

            var ads = envelope.Data ?? [];
            if (ads.Count == 0)
            {
                break;
            }

            for (var index = 0; index < ads.Count && orders.Count < target.PageSize; index++)
            {
                try
                {
                    orders.Add(Map(ads[index]));
                }
                catch (JsonException exception)
                {
                    throw new P2PCollectorException(
                        $"HTX P2P returned an invalid ad at page {page}, index {index}: {exception.Message}",
                        statusCode,
                        exception);
                }
            }

            page++;
        }

        logger.LogDebug(
            "HTX returned {OrderCount} ads for {TokenId}/{CurrencyId}, tradeType {TradeType}, pages {PagesFetched}.",
            orders.Count,
            tokenId,
            currencyId,
            tradeType,
            pagesFetched);

        return new P2PCollectionResult
        {
            HttpStatusCode = statusCode,
            Orders = orders,
        };
    }

    private async Task<(HtxTradeMarketResponse Envelope, int StatusCode)> FetchPageAsync(
        HttpClient client,
        ExchangeConfig exchange,
        int coinId,
        int currencyNumId,
        string tradeType,
        string tokenId,
        string currencyId,
        int page,
        CancellationToken cancellationToken)
    {
        var query = CollectorUri.Query(
            ("coinId", coinId.ToString(CultureInfo.InvariantCulture)),
            ("currency", currencyNumId.ToString(CultureInfo.InvariantCulture)),
            ("tradeType", tradeType),
            ("currPage", page.ToString(CultureInfo.InvariantCulture)),
            ("payMethod", "0"),
            ("acceptOrder", "0"),
            ("country", string.Empty),
            ("blockType", "general"),
            ("online", "1"),
            ("range", "0"),
            ("amount", string.Empty),
            ("onlyTradable", "false"));
        var requestUri = CollectorUri.Build(exchange, query, ExchangeKey);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };

        logger.LogDebug(
            "GET {RequestUri} ({TokenId}/{CurrencyId}, tradeType {TradeType}, page {Page}).",
            requestUri,
            tokenId,
            currencyId,
            tradeType,
            page);

        using var response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var statusCode = (int)response.StatusCode;

        if (!response.IsSuccessStatusCode)
        {
            throw new P2PCollectorException(
                $"HTX P2P returned HTTP {statusCode} ({response.ReasonPhrase}). " +
                $"Response: {Truncate(responseBody, ErrorBodyPreviewLength)}",
                statusCode);
        }

        HtxTradeMarketResponse? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<HtxTradeMarketResponse>(responseBody, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new P2PCollectorException(
                $"HTX P2P returned malformed JSON (HTTP {statusCode}).",
                statusCode,
                exception);
        }

        if (envelope is null)
        {
            throw new P2PCollectorException(
                $"HTX P2P returned an empty JSON document (HTTP {statusCode}).",
                statusCode);
        }

        if (envelope.Code != 200 || envelope.Success == false)
        {
            throw new P2PCollectorException(
                $"HTX P2P rejected the request: code={envelope.Code}, success={envelope.Success?.ToString() ?? "<null>"}, " +
                $"message={envelope.Message ?? "<null>"}.",
                statusCode);
        }

        return (envelope, statusCode);
    }

    private static P2POrder Map(HtxAd ad)
    {
        if (string.IsNullOrWhiteSpace(ad.Id))
        {
            throw new JsonException("Ad id is missing.");
        }

        if (string.IsNullOrWhiteSpace(ad.Uid))
        {
            throw new JsonException("Merchant uid is missing.");
        }

        if (string.IsNullOrWhiteSpace(ad.UserName))
        {
            throw new JsonException("Merchant name is missing.");
        }

        if (ad.Price <= 0)
        {
            throw new JsonException("Price must be positive.");
        }

        if (ad.TradeCount < 0
            || ad.MinTradeLimit < 0
            || ad.MaxTradeLimit <= 0
            || ad.MinTradeLimit > ad.MaxTradeLimit)
        {
            throw new JsonException(
                $"Invalid amount/limits (tradeCount={ad.TradeCount}, min={ad.MinTradeLimit}, max={ad.MaxTradeLimit}).");
        }

        if (ad.TradeMonthTimes < 0)
        {
            throw new JsonException("Monthly trade count must not be negative.");
        }

        if (ad.OrderCompleteRate is < 0 or > 100)
        {
            throw new JsonException($"orderCompleteRate must be between 0 and 100; got {ad.OrderCompleteRate}.");
        }

        var merchantLevel = OptionalJson.TryGetInt32(ad.MerchantLevel);
        var avgPayTime = OptionalJson.TryGetDecimal(ad.AvgPayTime);
        var payTime = OptionalJson.TryGetDecimal(ad.PayTime);
        return new P2POrder
        {
            Id = ad.Id,
            MerchantId = ad.Uid,
            MerchantName = ad.UserName,
            Price = ad.Price,
            AvailableQuantity = ad.TradeCount,
            MinAmount = ad.MinTradeLimit,
            MaxAmount = ad.MaxTradeLimit,
            PaymentMethodIds = GetPaymentMethodIds(ad),
            TradeCount = ad.TradeMonthTimes,
            CompletionRate = ad.OrderCompleteRate,
            IsVerified = merchantLevel is >= 1 || OptionalJson.TryGetBool(ad.IsVip) == true,
            IsOnline = OptionalJson.TryGetBool(ad.IsOnline) == true
                || OptionalJson.TryGetBool(ad.Online) == true,
            AvgReleaseTimeMinutes = avgPayTime is > 0m
                ? avgPayTime.Value
                : payTime is > 0m
                    ? payTime.Value
                    : null,
        };
    }

    private static string[] GetPaymentMethodIds(HtxAd ad)
    {
        if (ad.PayMethods is { Count: > 0 })
        {
            return ad.PayMethods
                .Select(static method => method.PayMethodId)
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Select(static id => id!)
                .ToArray();
        }

        return string.IsNullOrWhiteSpace(ad.PayMethod)
            ? Array.Empty<string>()
            : ad.PayMethod.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static string Truncate(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : normalized[..maxLength] + "...";
    }
}

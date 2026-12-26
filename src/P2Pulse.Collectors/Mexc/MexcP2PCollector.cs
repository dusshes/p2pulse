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

namespace P2Pulse.Collectors.Mexc;

/// <summary>
/// Публичный P2P-стакан MEXC. Внутренний Buy соответствует tradeType=BUY,
/// внутренний Sell — tradeType=SELL. Использует актуальный web endpoint MEXC,
/// которому нужен coinId и cookie-сессия, создаваемая первым запросом.
/// </summary>
public sealed class MexcP2PCollector(
    IHttpClientFactory httpClientFactory,
    ILogger<MexcP2PCollector> logger) : IP2PCollector
{
    public const string ExchangeKey = "MEXC";

    private const int MaxPageSize = 300;
    private const int ErrorBodyPreviewLength = 512;

    // MEXC использует для USDT не тикер, а строковый coinId из своего web API.
    private static readonly IReadOnlyDictionary<string, string> CoinIds =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["USDT"] = "128f589271cb4951b03e71e6323eb7be",
        };

    // Первый запрос создаёт cookie-сессию, без которой следующий запрос может получить 403.
    // Buy и Sell опрашиваются параллельно, поэтому сериализуем HTTP-вызовы MEXC.
    private static readonly SemaphoreSlim RequestGate = new(1, 1);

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
            throw new P2PCollectorException($"MEXC coin ID is not mapped for token '{tokenId}'.");
        }

        var tradeType = target.Side == P2PSide.Buy ? "BUY" : "SELL";
        var adOrderSort = target.Side == P2PSide.Buy ? "1" : "0";
        // Берем с запасом: часть выдачи составляют закрепленные и промо-объявления,
        // которые отбрасываются до финальной обрезки по target.PageSize.
        var fetchSize = Math.Min(100, target.PageSize * 3);
        var query = CollectorUri.Query(
            ("blockTrade", "false"),
            ("countryCode", string.Empty),
            ("tradeType", tradeType),
            ("currency", currencyId),
            ("payMethod", string.Empty),
            ("amount", string.Empty),
            ("coinId", coinId),
            ("coinName", tokenId),
            ("page", "1"),
            ("pageSize", fetchSize.ToString(CultureInfo.InvariantCulture)),
            ("certifiedMerchant", "false"),
            ("allowTrade", "false"),
            ("haveTrade", "false"),
            ("follow", "false"),
            ("adsType", "1"),
            ("adOrderSortField", "price"),
            ("adOrderSort", adOrderSort));
        var requestUri = CollectorUri.Build(exchange, query, ExchangeKey);

        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };

        var client = httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(ExchangeKey));
        logger.LogDebug(
            "GET {RequestUri} ({CoinName}/{CurrencyId}, tradeType {TradeType}, fetchSize {FetchSize}).",
            requestUri,
            tokenId,
            currencyId,
            tradeType,
            fetchSize);

        string responseBody;
        int statusCode;
        string? reasonPhrase;
        await RequestGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            statusCode = (int)response.StatusCode;
            reasonPhrase = response.ReasonPhrase;
        }
        finally
        {
            RequestGate.Release();
        }

        if (statusCode is < 200 or >= 300)
        {
            throw new P2PCollectorException(
                $"MEXC P2P returned HTTP {statusCode} ({reasonPhrase}). " +
                $"Response: {Truncate(responseBody, ErrorBodyPreviewLength)}",
                statusCode);
        }

        MexcMarketResponse? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<MexcMarketResponse>(responseBody, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new P2PCollectorException(
                $"MEXC P2P returned malformed JSON (HTTP {statusCode}).",
                statusCode,
                exception);
        }

        if (envelope is null)
        {
            throw new P2PCollectorException(
                $"MEXC P2P returned an empty JSON document (HTTP {statusCode}).",
                statusCode);
        }

        // Актуальный web endpoint отвечает code=0, старый контракт использовал code=200.
        if (envelope.Code is not (0 or 200))
        {
            throw new P2PCollectorException(
                $"MEXC P2P rejected the request: code={envelope.Code}, msg={envelope.Message ?? "<null>"}.",
                statusCode);
        }

        var ads = envelope.Data ?? [];
        var candidates = new List<P2POrder>(ads.Count);
        for (var index = 0; index < ads.Count; index++)
        {
            try
            {
                if (IsPromoted(ads[index]))
                {
                    continue;
                }

                var order = Map(ads[index]);
                if (order.TradeCount <= 0 || order.CompletionRate <= 0m)
                {
                    continue;
                }

                candidates.Add(order);
            }
            catch (JsonException exception)
            {
                throw new P2PCollectorException(
                    $"MEXC P2P returned an invalid ad at index {index}: {exception.Message}",
                    statusCode,
                    exception);
            }
        }

        var ordered = target.Side == P2PSide.Buy
            ? candidates.OrderByDescending(static order => order.Price)
            : candidates.OrderBy(static order => order.Price);
        var orders = ordered.Take(target.PageSize).ToArray();

        logger.LogDebug(
            "MEXC returned {OrderCount} clean ads for {CoinName}/{CurrencyId}, tradeType {TradeType}.",
            orders.Length,
            tokenId,
            currencyId,
            tradeType);

        return new P2PCollectionResult
        {
            HttpStatusCode = statusCode,
            Orders = orders,
        };
    }

    private static P2POrder Map(MexcAd ad)
    {
        if (string.IsNullOrWhiteSpace(ad.Id))
        {
            throw new JsonException("Ad id is missing.");
        }

        if (ad.Price <= 0)
        {
            throw new JsonException("Price must be positive.");
        }

        if (ad.AvailableQuantity < 0
            || ad.MinTradeLimit < 0
            || ad.MaxTradeLimit <= 0
            || ad.MinTradeLimit > ad.MaxTradeLimit)
        {
            throw new JsonException(
                $"Invalid amount/limits (availableQuantity={ad.AvailableQuantity}, " +
                $"min={ad.MinTradeLimit}, max={ad.MaxTradeLimit}).");
        }

        var merchantId = FirstNonEmpty(ad.MerchantId, ad.Merchant?.MemberId, ad.Merchant?.ImId)
            ?? throw new JsonException("Merchant id is missing.");
        var merchantName = FirstNonEmpty(ad.MerchantName, ad.Merchant?.NickName)
            ?? throw new JsonException("Merchant name is missing.");
        var orderCount = ad.OrderCount ?? ad.MerchantStatistics?.DoneLastMonthCount ?? 0;
        if (orderCount < 0)
        {
            throw new JsonException("Order count must not be negative.");
        }

        var completionSource = ad.CompletionRate ?? ad.MerchantStatistics?.ThirtyDayCompletionRate;
        var completionRate = completionSource is null ? 0m : ToPercentage(completionSource.Value);
        var merchant = ad.Merchant;
        var avgReleaseTime = Positive(
                OptionalJson.TryGetDecimal(ad.AvgReleaseTime))
            ?? Positive(OptionalJson.TryGetDecimal(merchant?.AvgReleaseTime ?? default));

        return new P2POrder
        {
            Id = ad.Id,
            MerchantId = merchantId,
            MerchantName = merchantName,
            Price = ad.Price,
            AvailableQuantity = ad.AvailableQuantity,
            MinAmount = ad.MinTradeLimit,
            MaxAmount = ad.MaxTradeLimit,
            PaymentMethodIds = ParsePaymentMethods(ad.PayMethod),
            TradeCount = orderCount,
            CompletionRate = completionRate,
            IsVerified = OptionalJson.TryGetBool(ad.IsVerified) == true
                || OptionalJson.TryGetBool(merchant?.IsVerified ?? default) == true
                || IsVerifiedMerchantType(ad.MerchantType)
                || IsVerifiedMerchantType(merchant?.MerchantType ?? default),
            IsOnline = OptionalJson.TryGetBool(ad.IsOnline)
                ?? OptionalJson.TryGetBool(merchant?.IsOnline ?? default)
                ?? true,
            AvgReleaseTimeMinutes = avgReleaseTime,
        };
    }

    private static bool IsVerifiedMerchantType(JsonElement merchantType)
    {
        var numeric = OptionalJson.TryGetDecimal(merchantType);
        if (numeric is not null)
        {
            return numeric >= 1m;
        }

        var tier = OptionalJson.TryGetString(merchantType);
        return tier is not null
            && (tier.Equals("merchant", StringComparison.OrdinalIgnoreCase)
                || tier.Equals("biz", StringComparison.OrdinalIgnoreCase)
                || tier.Equals("prime", StringComparison.OrdinalIgnoreCase)
                || tier.Equals("vip", StringComparison.OrdinalIgnoreCase)
                || tier.Equals("business", StringComparison.OrdinalIgnoreCase)
                || tier.Equals("verified", StringComparison.OrdinalIgnoreCase)
                || tier.Equals("certified", StringComparison.OrdinalIgnoreCase));
    }

    private static decimal? Positive(decimal? value)
    {
        return value is > 0m ? value : null;
    }

    private static bool IsPromoted(MexcAd ad)
    {
        // В orderTag MEXC помечает закрепленные, бонусные и доступные только новичкам
        // объявления: featured_ads, new_user_exclusive, buy_get_fee и т.п.
        return ad.OrderTag is not null
            && (!string.IsNullOrWhiteSpace(ad.OrderTag.I18nKey)
                || !string.IsNullOrWhiteSpace(ad.OrderTag.TagName));
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        return values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value))?.Trim();
    }

    private static decimal ToPercentage(decimal value)
    {
        if (value is < 0 or > 100)
        {
            throw new JsonException($"Completion rate must be between 0 and 100; got {value}.");
        }

        // В актуальном web API thirtyDayCompletionRate приходит долей (1.0 = 100%),
        // в старом/плоском контракте completionRate мог быть уже процентом.
        return value <= 1m ? value * 100m : value;
    }

    private static string[] ParsePaymentMethods(JsonElement payMethod)
    {
        switch (payMethod.ValueKind)
        {
            case JsonValueKind.Undefined:
            case JsonValueKind.Null:
                return Array.Empty<string>();
            case JsonValueKind.String:
                return (payMethod.GetString() ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            case JsonValueKind.Array:
                var methods = new List<string>();
                foreach (var element in payMethod.EnumerateArray())
                {
                    if (element.ValueKind == JsonValueKind.String)
                    {
                        var value = element.GetString();
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            methods.Add(value.Trim());
                        }
                    }
                    else if (element.ValueKind == JsonValueKind.Number)
                    {
                        methods.Add(element.GetRawText());
                    }
                    else
                    {
                        throw new JsonException("payMethod array must contain only strings or numbers.");
                    }
                }

                return methods.ToArray();
            default:
                throw new JsonException("payMethod must be a comma-separated string or an array.");
        }
    }

    private static string Truncate(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : normalized[..maxLength] + "...";
    }
}

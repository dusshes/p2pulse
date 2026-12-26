using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using P2Pulse.Collectors.Serialization;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;

namespace P2Pulse.Collectors.Bybit;

/// <summary>
/// Сборщик публичного P2P-стакана Bybit. Использует тот же POST-эндпоинт, что и
/// веб-клиент Bybit; API-ключи и пользовательская авторизация не требуются.
/// </summary>
public sealed class BybitP2PCollector(
    IHttpClientFactory httpClientFactory,
    ILogger<BybitP2PCollector> logger) : IP2PCollector
{
    public const string ExchangeKey = "Bybit";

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

        var requestUri = BuildRequestUri(exchange);
        var requestDto = new BybitOnlineAdsRequest(
            UserId: string.Empty,
            TokenId: target.TokenId.Trim().ToUpperInvariant(),
            CurrencyId: target.CurrencyId.Trim().ToUpperInvariant(),
            Payment: Array.Empty<string>(),
            Side: ((int)target.Side).ToString(CultureInfo.InvariantCulture),
            Size: target.PageSize.ToString(CultureInfo.InvariantCulture),
            Page: "1",
            Amount: string.Empty,
            AuthMaker: false,
            CanTrade: false);

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
            Content = JsonContent.Create(requestDto, options: JsonOptions),
        };

        var client = httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(exchange.Name));
        logger.LogDebug(
            "POST {RequestUri} ({TokenId}/{CurrencyId}, side {Side}, size {PageSize}).",
            requestUri,
            target.TokenId,
            target.CurrencyId,
            (int)target.Side,
            target.PageSize);

        using var response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var statusCode = (int)response.StatusCode;

        if (!response.IsSuccessStatusCode)
        {
            throw new P2PCollectorException(
                $"Bybit P2P returned HTTP {statusCode} ({response.ReasonPhrase}). " +
                $"Response: {Truncate(responseBody, ErrorBodyPreviewLength)}",
                statusCode);
        }

        BybitOnlineAdsResponse? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<BybitOnlineAdsResponse>(responseBody, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new P2PCollectorException(
                $"Bybit P2P returned malformed JSON (HTTP {statusCode}).",
                statusCode,
                exception);
        }

        if (envelope is null)
        {
            throw new P2PCollectorException(
                $"Bybit P2P returned an empty JSON document (HTTP {statusCode}).",
                statusCode);
        }

        if (envelope.ReturnCode != 0)
        {
            throw new P2PCollectorException(
                $"Bybit P2P rejected the request: ret_code={envelope.ReturnCode}, " +
                $"ret_msg={envelope.ReturnMessage ?? "<null>"}.",
                statusCode);
        }

        var ads = envelope.Result
            ?? throw new P2PCollectorException(
                $"Bybit P2P response does not contain 'result' (HTTP {statusCode}).",
                statusCode);
        var items = ads.Items ?? [];
        var orders = new P2POrder[items.Count];
        for (var index = 0; index < items.Count; index++)
        {
            try
            {
                orders[index] = Map(items[index]);
            }
            catch (JsonException exception)
            {
                throw new P2PCollectorException(
                    $"Bybit P2P returned an invalid ad at index {index}: {exception.Message}",
                    statusCode,
                    exception);
            }
        }

        logger.LogDebug(
            "Bybit returned {OrderCount} ads for {TokenId}/{CurrencyId}.",
            orders.Length,
            target.TokenId,
            target.CurrencyId);

        return new P2PCollectionResult
        {
            HttpStatusCode = statusCode,
            Orders = orders,
        };
    }

    private static P2POrder Map(BybitOnlineAd ad)
    {
        if (string.IsNullOrWhiteSpace(ad.Id))
        {
            throw new JsonException("Ad id is missing.");
        }

        if (string.IsNullOrWhiteSpace(ad.NickName))
        {
            throw new JsonException("Merchant nickname is missing.");
        }

        if (ad.Price <= 0)
        {
            throw new JsonException("Price must be positive.");
        }

        if (ad.LastQuantity < 0 || ad.MinAmount < 0 || ad.MaxAmount <= 0 || ad.MinAmount > ad.MaxAmount)
        {
            throw new JsonException(
                $"Invalid volume/limits (lastQuantity={ad.LastQuantity}, minAmount={ad.MinAmount}, maxAmount={ad.MaxAmount}).");
        }

        if (ad.RecentOrderNum < 0)
        {
            throw new JsonException("Recent order count must not be negative.");
        }

        if (ad.RecentExecuteRate is < 0 or > 100)
        {
            throw new JsonException($"Completion rate must be between 0 and 100; got {ad.RecentExecuteRate}.");
        }

        var avgReleaseTime = OptionalJson.TryGetDecimal(ad.AvgReleaseTime);
        return new P2POrder
        {
            Id = ad.Id,
            MerchantId = (ad.UserId ?? string.Empty).Trim(),
            MerchantName = ad.NickName,
            Price = ad.Price,
            AvailableQuantity = ad.LastQuantity,
            MinAmount = ad.MinAmount,
            MaxAmount = ad.MaxAmount,
            PaymentMethodIds = ad.Payments is null ? Array.Empty<string>() : ad.Payments.ToArray(),
            TradeCount = ad.RecentOrderNum,
            CompletionRate = ad.RecentExecuteRate,
            IsVerified = OptionalJson.TryGetInt32(ad.AuthStatus) == 1
                || OptionalJson.TryGetBool(ad.IsBusinessAccount) == true,
            IsOnline = OptionalJson.TryGetBool(ad.IsOnline) == true,
            AvgReleaseTimeMinutes = avgReleaseTime is > 0m ? avgReleaseTime.Value : null,
        };
    }

    private static Uri BuildRequestUri(ExchangeConfig exchange)
    {
        if (string.IsNullOrWhiteSpace(exchange.BaseUrl) || string.IsNullOrWhiteSpace(exchange.Endpoint))
        {
            throw new ArgumentException("BaseUrl and Endpoint must not be empty.", nameof(exchange));
        }

        var combined = $"{exchange.BaseUrl.TrimEnd('/')}/{exchange.Endpoint.TrimStart('/')}";
        if (!Uri.TryCreate(combined, UriKind.Absolute, out var requestUri)
            || (requestUri.Scheme != Uri.UriSchemeHttp && requestUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException(
                $"BaseUrl + Endpoint must form an absolute HTTP(S) URL; got '{combined}'.",
                nameof(exchange));
        }

        return requestUri;
    }

    private static string Truncate(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength
            ? normalized
            : normalized[..maxLength] + "...";
    }
}

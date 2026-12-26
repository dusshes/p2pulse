using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using P2Pulse.Collectors.Mexc;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Models;
using P2Pulse.Tests.Support;

namespace P2Pulse.Tests;

public sealed class MexcP2PCollectorTests
{
    private const string NestedBuyResponse = """
        {
          "responseTime": 1798212533393,
          "msg": "success",
          "code": 0,
          "data": [
            {
              "id": "buy-zero-orders",
              "price": "28000",
              "availableQuantity": "20000",
              "coinName": "USDT",
              "currency": "VND",
              "tradeType": 0,
              "payMethod": "1,20,37,64",
              "merchant": {
                "memberId": "merchant-zero",
                "nickName": "ZeroHistory"
              },
              "merchantStatistics": {
                "doneLastMonthCount": 0,
                "thirtyDayCompletionRate": 0.0
              },
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000"
            },
            {
              "id": "buy-featured-promo",
              "price": "29000",
              "availableQuantity": "500",
              "coinName": "USDT",
              "currency": "VND",
              "tradeType": 0,
              "payMethod": "1",
              "merchant": {
                "memberId": "merchant-featured",
                "nickName": "FeePromo"
              },
              "merchantStatistics": {
                "doneLastMonthCount": 500,
                "thirtyDayCompletionRate": 1.0
              },
              "orderTag": {
                "id": 1,
                "i18nKey": "mc_p2p_tags_buy_get_fee"
              },
              "minTradeLimit": "1000000",
              "maxTradeLimit": "100000000"
            },
            {
              "id": "buy-mid-26280",
              "price": "26280",
              "availableQuantity": "50",
              "coinName": "USDT",
              "currency": "VND",
              "tradeType": 0,
              "payMethod": ["1", "37"],
              "merchant": {
                "memberId": "merchant-mid",
                "nickName": "MakerMid"
              },
              "merchantStatistics": {
                "doneLastMonthCount": 100,
                "thirtyDayCompletionRate": 0.97
              },
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000",
              "isVerified": true
            },
            {
              "id": "buy-high-26305",
              "price": 26305.0,
              "availableQuantity": 200,
              "coinName": "USDT",
              "currency": "VND",
              "tradeType": 0,
              "payMethod": "1,20",
              "merchant": {
                "memberId": "merchant-high",
                "nickName": "MakerHigh"
              },
              "merchantStatistics": {
                "doneLastMonthCount": 465,
                "thirtyDayCompletionRate": 1.0
              },
              "minTradeLimit": 1000000.0,
              "maxTradeLimit": 100000000.0,
              "merchantType": 2,
              "isOnline": false,
              "avgReleaseTime": "8.5"
            },
            {
              "id": "buy-zero-rate",
              "price": "27500",
              "availableQuantity": "100",
              "coinName": "USDT",
              "currency": "VND",
              "tradeType": 0,
              "payMethod": "1",
              "merchant": {
                "memberId": "merchant-zero-rate",
                "nickName": "ZeroRate"
              },
              "merchantStatistics": {
                "doneLastMonthCount": 5,
                "thirtyDayCompletionRate": 0.0
              },
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000"
            },
            {
              "id": "buy-new-user-promo",
              "price": "28500",
              "availableQuantity": "500",
              "coinName": "USDT",
              "currency": "VND",
              "tradeType": 0,
              "payMethod": "1",
              "merchant": {
                "memberId": "merchant-new-user",
                "nickName": "NewUserPromo"
              },
              "merchantStatistics": {
                "doneLastMonthCount": 100,
                "thirtyDayCompletionRate": 1.0
              },
              "orderTag": {
                "id": 2,
                "i18nKey": "mc_merchant_new_user_exclusive"
              },
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000"
            }
          ]
        }
        """;

    private const string FlatSellResponse = """
        {
          "code": 200,
          "msg": "success",
          "data": [
            {
              "id": "sell-26395",
              "merchantId": "legacy-26395",
              "merchantName": "Legacy High",
              "price": "26395",
              "availableQuantity": "100",
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000",
              "payMethod": "1, 20",
              "orderCount": 100,
              "completionRate": "95"
            },
            {
              "id": "sell-26200",
              "merchantId": "legacy-26200",
              "merchantName": "Legacy Low",
              "price": "26200",
              "availableQuantity": "200",
              "minTradeLimit": "2000000",
              "maxTradeLimit": "80000000",
              "payMethod": ["1", "37"],
              "orderCount": "332",
              "completionRate": 100,
              "isOnline": true,
              "avgReleaseTime": 12.5
            },
            {
              "id": "sell-26250",
              "merchantId": "legacy-26250",
              "merchantName": "Legacy Mid",
              "price": "26250",
              "availableQuantity": "50",
              "minTradeLimit": "1000000",
              "maxTradeLimit": "30000000",
              "payMethod": "1",
              "orderCount": 50,
              "completionRate": "98",
              "merchantType": 0,
              "isVerified": false,
              "isOnline": false,
              "avgReleaseTime": 0
            },
            {
              "id": "sell-zero-orders",
              "merchantId": "legacy-zero-orders",
              "merchantName": "ZeroOrders",
              "price": "25000",
              "availableQuantity": "100",
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000",
              "payMethod": "1",
              "orderCount": 0,
              "completionRate": "100"
            },
            {
              "id": "sell-zero-rate",
              "merchantId": "legacy-zero-rate",
              "merchantName": "ZeroRate",
              "price": "26100",
              "availableQuantity": "100",
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000",
              "payMethod": "1",
              "orderCount": 10,
              "completionRate": 0
            }
          ]
        }
        """;

    [Fact]
    public async Task CollectAsync_BuyTarget_FiltersPromoAndZeroHistory_ThenSortsDescendingBeforeTrimming()
    {
        using var response = JsonResponse(HttpStatusCode.OK, NestedBuyResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var factory = new StubHttpClientFactory(client);
        var collector = new MexcP2PCollector(factory, NullLogger<MexcP2PCollector>.Instance);
        var target = CreateTarget(P2PSide.Buy, pageSize: 2);

        var result = await collector.CollectAsync(CreateExchange(), target, CancellationToken.None);

        Assert.Equal(200, result.HttpStatusCode);
        Assert.Equal(2, result.Orders.Count);
        Assert.Equal("P2Pulse:MEXC", factory.RequestedClientName);
        Assert.Equal(HttpMethod.Get, handler.Method);
        Assert.Equal("www.mexc.com", handler.RequestUri!.Host);
        Assert.Equal("/api/platform/p2p/api/market", handler.RequestUri.AbsolutePath);

        var query = QueryString.Parse(handler.RequestUri);
        Assert.Equal(17, query.Count);
        Assert.Equal("false", query["blockTrade"]);
        Assert.Equal(string.Empty, query["countryCode"]);
        Assert.Equal("BUY", query["tradeType"]);
        Assert.Equal("VND", query["currency"]);
        Assert.Equal(string.Empty, query["payMethod"]);
        Assert.Equal(string.Empty, query["amount"]);
        Assert.Equal("128f589271cb4951b03e71e6323eb7be", query["coinId"]);
        Assert.Equal("USDT", query["coinName"]);
        Assert.Equal("1", query["page"]);
        Assert.Equal("6", query["pageSize"]);
        Assert.Equal("false", query["certifiedMerchant"]);
        Assert.Equal("false", query["allowTrade"]);
        Assert.Equal("false", query["haveTrade"]);
        Assert.Equal("false", query["follow"]);
        Assert.Equal("1", query["adsType"]);
        Assert.Equal("price", query["adOrderSortField"]);
        Assert.Equal("1", query["adOrderSort"]);

        var first = result.Orders[0];
        Assert.Equal("buy-high-26305", first.Id);
        Assert.Equal("merchant-high", first.MerchantId);
        Assert.Equal("MakerHigh", first.MerchantName);
        Assert.Equal(26305m, first.Price);
        Assert.Equal(200m, first.AvailableQuantity);
        Assert.Equal(1000000m, first.MinAmount);
        Assert.Equal(100000000m, first.MaxAmount);
        Assert.Equal(new[] { "1", "20" }, first.PaymentMethodIds);
        Assert.Equal(465, first.TradeCount);
        Assert.Equal(100m, first.CompletionRate);
        Assert.True(first.IsVerified);
        Assert.False(first.IsOnline);
        Assert.Equal(8.5m, first.AvgReleaseTimeMinutes);

        var second = result.Orders[1];
        Assert.Equal("buy-mid-26280", second.Id);
        Assert.Equal("merchant-mid", second.MerchantId);
        Assert.Equal("MakerMid", second.MerchantName);
        Assert.Equal(26280m, second.Price);
        Assert.Equal(50m, second.AvailableQuantity);
        Assert.Equal(new[] { "1", "37" }, second.PaymentMethodIds);
        Assert.Equal(100, second.TradeCount);
        Assert.Equal(97m, second.CompletionRate);
        Assert.True(second.IsVerified);
        Assert.True(second.IsOnline);
        Assert.Null(second.AvgReleaseTimeMinutes);
        Assert.Equal(new[] { "buy-high-26305", "buy-mid-26280" }, result.Orders.Select(order => order.Id));
    }

    [Fact]
    public async Task CollectAsync_SellTarget_FiltersZeroHistory_ThenSortsAscendingBeforeTrimming_AndMapsFlatContract()
    {
        using var response = JsonResponse(HttpStatusCode.OK, FlatSellResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new MexcP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<MexcP2PCollector>.Instance);

        var result = await collector.CollectAsync(
            CreateExchange(),
            CreateTarget(P2PSide.Sell, pageSize: 2),
            CancellationToken.None);

        var query = QueryString.Parse(handler.RequestUri!);
        Assert.Equal("SELL", query["tradeType"]);
        Assert.Equal("0", query["adOrderSort"]);
        Assert.Equal("6", query["pageSize"]);
        Assert.Equal(new[] { "sell-26200", "sell-26250" }, result.Orders.Select(order => order.Id));

        var first = result.Orders[0];
        Assert.Equal("legacy-26200", first.MerchantId);
        Assert.Equal("Legacy Low", first.MerchantName);
        Assert.Equal(26200m, first.Price);
        Assert.Equal(200m, first.AvailableQuantity);
        Assert.Equal(2000000m, first.MinAmount);
        Assert.Equal(80000000m, first.MaxAmount);
        Assert.Equal(new[] { "1", "37" }, first.PaymentMethodIds);
        Assert.Equal(332, first.TradeCount);
        Assert.Equal(100m, first.CompletionRate);
        Assert.False(first.IsVerified);
        Assert.True(first.IsOnline);
        Assert.Equal(12.5m, first.AvgReleaseTimeMinutes);

        var second = result.Orders[1];
        Assert.Equal("legacy-26250", second.MerchantId);
        Assert.Equal("Legacy Mid", second.MerchantName);
        Assert.Equal(26250m, second.Price);
        Assert.Equal(new[] { "1" }, second.PaymentMethodIds);
        Assert.Equal(50, second.TradeCount);
        Assert.Equal(98m, second.CompletionRate);
        Assert.False(second.IsVerified);
        Assert.False(second.IsOnline);
        Assert.Null(second.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_NestedMerchantTypeTier_MarksMerchantVerified_AndDefaultsOnlineTrue()
    {
        const string responseJson = """
            {
              "code": 0,
              "msg": "success",
              "data": [
                {
                  "id": "nested-tier-1",
                  "price": "26300",
                  "availableQuantity": "100",
                  "payMethod": "1",
                  "merchant": {
                    "memberId": "merchant-tier",
                    "nickName": "TierMerchant",
                    "merchantType": "prime"
                  },
                  "merchantStatistics": {
                    "doneLastMonthCount": 100,
                    "thirtyDayCompletionRate": 1.0
                  },
                  "minTradeLimit": "1000000",
                  "maxTradeLimit": "50000000"
                }
              ]
            }
            """;
        using var response = JsonResponse(HttpStatusCode.OK, responseJson);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new MexcP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<MexcP2PCollector>.Instance);

        var result = await collector.CollectAsync(
            CreateExchange(),
            CreateTarget(P2PSide.Buy, pageSize: 2),
            CancellationToken.None);

        var order = Assert.Single(result.Orders);
        Assert.True(order.IsVerified);
        Assert.True(order.IsOnline);
        Assert.Null(order.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_ApiErrorCode_ThrowsCollectorException()
    {
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """{"code":501,"msg":"Your request cannot be processed at this moment.","data":[]}""");
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new MexcP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<MexcP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Equal(200, exception.HttpStatusCode);
        Assert.Contains("code=501", exception.Message, StringComparison.Ordinal);
        Assert.Contains("cannot be processed", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CollectAsync_InvalidPrice_ThrowsCollectorException()
    {
        const string invalidResponse = """
            {
              "code": 0,
              "msg": "success",
              "data": [
                {
                  "id": "broken",
                  "price": "0",
                  "availableQuantity": "100",
                  "minTradeLimit": "1000000",
                  "maxTradeLimit": "50000000",
                  "payMethod": "1",
                  "merchant": { "memberId": "merchant", "nickName": "Broken" },
                  "merchantStatistics": { "doneLastMonthCount": 1, "thirtyDayCompletionRate": 1.0 }
                }
              ]
            }
            """;
        using var response = JsonResponse(HttpStatusCode.OK, invalidResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new MexcP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<MexcP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Contains("index 0", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Price must be positive", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CollectAsync_UnknownCoinId_ThrowsBeforeHttpRequest()
    {
        using var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("HTTP must not be called for an unmapped coin."));
        using var client = new HttpClient(handler);
        var collector = new MexcP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<MexcP2PCollector>.Instance);
        var target = CreateTarget();
        var unknown = new PollingTarget
        {
            Exchange = target.Exchange,
            TokenId = "DOGE",
            CurrencyId = target.CurrencyId,
            Side = target.Side,
            PageSize = target.PageSize,
        };

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), unknown, CancellationToken.None));

        Assert.Contains("MEXC coin ID is not mapped", exception.Message, StringComparison.Ordinal);
        Assert.Contains("DOGE", exception.Message, StringComparison.Ordinal);
    }

    private static ExchangeConfig CreateExchange()
    {
        return new ExchangeConfig
        {
            Name = "MEXC",
            Enabled = true,
            BaseUrl = "https://www.mexc.com",
            Endpoint = "/api/platform/p2p/api/market",
            PollingIntervalSeconds = 30,
        };
    }

    private static PollingTarget CreateTarget(P2PSide side = P2PSide.Buy, int pageSize = 10)
    {
        return new PollingTarget
        {
            Exchange = "MEXC",
            TokenId = "USDT",
            CurrencyId = "VND",
            Side = side,
            PageSize = pageSize,
        };
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
    {
        return new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}

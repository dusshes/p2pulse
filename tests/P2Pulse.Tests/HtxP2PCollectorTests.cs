using System.Net;
using System.Text;
using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using P2Pulse.Collectors.Htx;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Models;
using P2Pulse.Tests.Support;

namespace P2Pulse.Tests;

public sealed class HtxP2PCollectorTests
{
    private const string BuyResponse = """
        {
          "code": 200,
          "message": "Success",
          "totalCount": 22,
          "data": [
            {
              "id": 1331160,
              "uid": 576549403,
              "userName": "TrusterCrypto",
              "price": "26150.00",
              "tradeCount": "200000.000000",
              "minTradeLimit": "10000000.00",
              "maxTradeLimit": "117900000.00",
              "payMethods": [
                { "payMethodId": 1, "name": "Bank Transfer" },
                { "payMethodId": 33 },
                { "payMethodId": "49" }
              ],
              "payMethod": "1,33,49",
              "orderCompleteRate": "98",
              "tradeMonthTimes": 25,
              "merchantLevel": 1,
              "isVip": false,
              "isOnline": 1,
              "avgPayTime": "3.5"
            },
            {
              "id": "1331351",
              "uid": "576175104",
              "userName": "Suqyora",
              "price": 26165.5,
              "tradeCount": 500,
              "minTradeLimit": 2000000,
              "maxTradeLimit": 100000000,
              "payMethods": [
                { "payMethodId": "1" }
              ],
              "payMethod": "1,33",
              "orderCompleteRate": "100",
              "tradeMonthTimes": "26",
              "merchantLevel": 0,
              "isVip": true,
              "isOnline": 0,
              "online": 1,
              "payTime": 7
            },
            {
              "id": 1331999,
              "uid": 576199999,
              "userName": "Third",
              "price": "26200",
              "tradeCount": "1",
              "minTradeLimit": "1",
              "maxTradeLimit": "2",
              "payMethods": [],
              "orderCompleteRate": "0",
              "tradeMonthTimes": 0
            }
          ]
        }
        """;

    private const string SellResponse = """
        {
          "code": 200,
          "message": "Success",
          "data": [
            {
              "id": "s-1",
              "uid": 1,
              "userName": "SellerOne",
              "price": "26350.00",
              "tradeCount": "42.5",
              "minTradeLimit": "1000000",
              "maxTradeLimit": "50000000",
              "payMethods": null,
              "payMethod": "1, 33, 49",
              "orderCompleteRate": "99.5",
              "tradeMonthTimes": 7
            }
          ]
        }
        """;

    [Fact]
    public async Task CollectAsync_BuyTarget_RequestsBuyTradeType_AndMapsHtxResponse()
    {
        using var response = JsonResponse(HttpStatusCode.OK, BuyResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var factory = new StubHttpClientFactory(client);
        var collector = new HtxP2PCollector(factory, NullLogger<HtxP2PCollector>.Instance);
        var target = CreateTarget(P2PSide.Buy, pageSize: 2);

        var result = await collector.CollectAsync(CreateExchange(), target, CancellationToken.None);

        Assert.Equal(200, result.HttpStatusCode);
        Assert.Equal(2, result.Orders.Count);
        Assert.Equal("P2Pulse:HTX", factory.RequestedClientName);
        Assert.Equal(HttpMethod.Get, handler.Method);
        Assert.Equal("htx.com", handler.RequestUri!.Host);
        Assert.Equal("/-/x/otc/v1/data/trade-market", handler.RequestUri.AbsolutePath);

        var query = QueryString.Parse(handler.RequestUri);
        Assert.Equal(12, query.Count);
        Assert.Equal("2", query["coinId"]);
        Assert.Equal("5", query["currency"]);
        Assert.Equal("buy", query["tradeType"]);
        Assert.Equal("1", query["currPage"]);
        Assert.Equal("0", query["payMethod"]);
        Assert.Equal("0", query["acceptOrder"]);
        Assert.Equal(string.Empty, query["country"]);
        Assert.Equal("general", query["blockType"]);
        Assert.Equal("1", query["online"]);
        Assert.Equal("0", query["range"]);
        Assert.Equal(string.Empty, query["amount"]);
        Assert.Equal("false", query["onlyTradable"]);

        var first = result.Orders[0];
        Assert.Equal("1331160", first.Id);
        Assert.Equal("576549403", first.MerchantId);
        Assert.Equal("TrusterCrypto", first.MerchantName);
        Assert.Equal(26150m, first.Price);
        Assert.Equal(200000m, first.AvailableQuantity);
        Assert.Equal(10000000m, first.MinAmount);
        Assert.Equal(117900000m, first.MaxAmount);
        Assert.Equal(new[] { "1", "33", "49" }, first.PaymentMethodIds);
        Assert.Equal(25, first.TradeCount);
        Assert.Equal(98m, first.CompletionRate);
        Assert.True(first.IsVerified);
        Assert.True(first.IsOnline);
        Assert.Equal(3.5m, first.AvgReleaseTimeMinutes);

        var second = result.Orders[1];
        Assert.Equal("1331351", second.Id);
        Assert.Equal("576175104", second.MerchantId);
        Assert.Equal("Suqyora", second.MerchantName);
        Assert.Equal(26165.5m, second.Price);
        Assert.Equal(500m, second.AvailableQuantity);
        Assert.Equal(new[] { "1" }, second.PaymentMethodIds);
        Assert.Equal(26, second.TradeCount);
        Assert.Equal(100m, second.CompletionRate);
        Assert.True(second.IsVerified);
        Assert.True(second.IsOnline);
        Assert.Equal(7m, second.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_SellTarget_RequestsSellTradeType_AndFallsBackToPayMethodString()
    {
        using var response = JsonResponse(HttpStatusCode.OK, SellResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new HtxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<HtxP2PCollector>.Instance);

        var result = await collector.CollectAsync(
            CreateExchange(),
            CreateTarget(P2PSide.Sell, pageSize: 10),
            CancellationToken.None);

        Assert.Equal("sell", QueryString.Parse(handler.RequestUri!)["tradeType"]);
        var order = Assert.Single(result.Orders);
        Assert.Equal("s-1", order.Id);
        Assert.Equal(26350m, order.Price);
        Assert.Equal(42.5m, order.AvailableQuantity);
        Assert.Equal(new[] { "1", "33", "49" }, order.PaymentMethodIds);
        Assert.Equal(99.5m, order.CompletionRate);
        Assert.Equal(7, order.TradeCount);
        Assert.False(order.IsVerified);
        Assert.False(order.IsOnline);
        Assert.Null(order.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_ReadsNextPage_WhenPageSizeExceedsHtxApiPageSize()
    {
        var requestedPages = new List<int>();
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            var page = int.Parse(
                QueryString.Parse(request.RequestUri!)["currPage"],
                CultureInfo.InvariantCulture);
            requestedPages.Add(page);
            var items = Enumerable.Range(0, 10).Select(index => $$"""
                {
                  "id": "{{page}}-{{index}}",
                  "uid": 1,
                  "userName": "Merchant",
                  "price": "26150.00",
                  "tradeCount": "100",
                  "minTradeLimit": "1000000",
                  "maxTradeLimit": "50000000",
                  "payMethods": [{ "payMethodId": 1 }],
                  "orderCompleteRate": "100",
                  "tradeMonthTimes": 1
                }
                """);
            var json = $$"""
                {
                  "code": 200,
                  "success": true,
                  "pageSize": 10,
                  "totalPage": 2,
                  "currPage": {{page}},
                  "data": [{{string.Join(",", items)}}]
                }
                """;
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, json));
        });
        using var client = new HttpClient(handler);
        var collector = new HtxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<HtxP2PCollector>.Instance);

        var result = await collector.CollectAsync(
            CreateExchange(),
            CreateTarget(P2PSide.Buy, pageSize: 20),
            CancellationToken.None);

        Assert.Equal(20, result.Orders.Count);
        Assert.Equal(new[] { 1, 2 }, requestedPages);
        Assert.Equal("1-0", result.Orders[0].Id);
        Assert.Equal("2-9", result.Orders[19].Id);
    }

    [Fact]
    public async Task CollectAsync_UnknownCurrency_ThrowsBeforeHttpRequest()
    {
        using var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("HTTP must not be called for an unmapped currency."));
        using var client = new HttpClient(handler);
        var collector = new HtxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<HtxP2PCollector>.Instance);
        var target = CreateTarget();
        var unknown = new PollingTarget
        {
            Exchange = target.Exchange,
            TokenId = target.TokenId,
            CurrencyId = "XYZ",
            Side = target.Side,
            PageSize = target.PageSize,
        };

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), unknown, CancellationToken.None));

        Assert.Contains("HTX currency ID is not mapped", exception.Message, StringComparison.Ordinal);
        Assert.Contains("XYZ", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(200, false)]
    public async Task CollectAsync_ApiErrorOrSuccessFalse_ThrowsCollectorException(int code, bool success)
    {
        var json = $$"""
            {"code":{{code}},"success":{{success.ToString().ToLowerInvariant()}},"message":"rejected","data":[]}
            """;
        using var response = JsonResponse(HttpStatusCode.OK, json);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new HtxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<HtxP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Contains($"code={code}", exception.Message, StringComparison.Ordinal);
        Assert.Contains("rejected", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CollectAsync_InvalidCompletionRate_ThrowsCollectorException()
    {
        const string invalidResponse = """
            {
              "code": 200,
              "success": true,
              "data": [
                {
                  "id": 1,
                  "uid": 2,
                  "userName": "Broken",
                  "price": "26150",
                  "tradeCount": "10",
                  "minTradeLimit": "100",
                  "maxTradeLimit": "200",
                  "payMethods": [],
                  "orderCompleteRate": "150",
                  "tradeMonthTimes": 1
                }
              ]
            }
            """;
        using var response = JsonResponse(HttpStatusCode.OK, invalidResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new HtxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<HtxP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Contains("index 0", exception.Message, StringComparison.Ordinal);
        Assert.Contains("orderCompleteRate", exception.Message, StringComparison.Ordinal);
    }

    private static ExchangeConfig CreateExchange()
    {
        return new ExchangeConfig
        {
            Name = "HTX",
            Enabled = true,
            BaseUrl = "https://htx.com",
            Endpoint = "/-/x/otc/v1/data/trade-market",
            PollingIntervalSeconds = 30,
        };
    }

    private static PollingTarget CreateTarget(P2PSide side = P2PSide.Buy, int pageSize = 10)
    {
        return new PollingTarget
        {
            Exchange = "HTX",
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

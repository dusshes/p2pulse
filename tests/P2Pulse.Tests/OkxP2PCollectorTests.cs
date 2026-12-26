using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using P2Pulse.Collectors.Okx;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Models;
using P2Pulse.Tests.Support;

namespace P2Pulse.Tests;

public sealed class OkxP2PCollectorTests
{
    private const string SellBookResponse = """
        {
          "code": 0,
          "msg": "",
          "data": {
            "buy": [],
            "sell": [
              {
                "id": "261110113501659",
                "publicUserId": "a0b46e3264",
                "nickName": "VũBằng",
                "price": "25799",
                "availableAmount": "27.19",
                "quoteMinAmountPerOrder": "120000",
                "quoteMaxAmountPerOrder": "120000",
                "paymentMethods": ["bank"],
                "completedOrderQuantity": 2278,
                "completedRate": "0.9895",
                "userType": "CERTIFIED",
                "isOnline": true,
                "avgReleaseTime": "125"
              },
              {
                "id": "261224130833985",
                "publicUserId": "6d6ad480e7",
                "nickName": "Ăn_Bánh_Uống_Sữa",
                "price": 25810.5,
                "availableAmount": 20000,
                "quoteMinAmountPerOrder": 50000000,
                "quoteMaxAmountPerOrder": 526900000,
                "paymentMethods": ["bank", "momo"],
                "completedOrderQuantity": "59",
                "completedRate": 1.0,
                "userType": "common",
                "isOnline": false
              },
              {
                "id": "third-ad",
                "publicUserId": "third-user",
                "nickName": "Third",
                "price": "25900",
                "availableAmount": "1",
                "quoteMinAmountPerOrder": "1000",
                "quoteMaxAmountPerOrder": "2000",
                "paymentMethods": [],
                "completedOrderQuantity": 1,
                "completedRate": "0.5"
              }
            ]
          }
        }
        """;

    private const string BuyBookResponse = """
        {
          "code": "0",
          "data": {
            "buy": [
              {
                "id": "261224130833986",
                "publicUserId": "ad1e7a322e",
                "nickName": "Seller",
                "price": "26345",
                "availableAmount": "20000.00",
                "quoteMinAmountPerOrder": "50000001",
                "quoteMaxAmountPerOrder": "526900000",
                "paymentMethods": ["bank"],
                "completedOrderQuantity": 2051,
                "completedRate": "0.9785",
                "userType": "certified",
                "isOnline": true,
                "avgReleaseTime": 90
              }
            ],
            "sell": []
          }
        }
        """;

    [Fact]
    public async Task CollectAsync_SellTarget_RequestsOkxSellBook_AndMapsResponse()
    {
        using var response = JsonResponse(HttpStatusCode.OK, SellBookResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var factory = new StubHttpClientFactory(client);
        var collector = new OkxP2PCollector(factory, NullLogger<OkxP2PCollector>.Instance);
        var target = CreateTarget(P2PSide.Sell, pageSize: 2);

        var result = await collector.CollectAsync(CreateExchange(), target, CancellationToken.None);

        Assert.Equal(200, result.HttpStatusCode);
        Assert.Equal(2, result.Orders.Count);
        Assert.Equal("P2Pulse:OKX", factory.RequestedClientName);
        Assert.Equal(HttpMethod.Get, handler.Method);
        Assert.Equal("okx.com", handler.RequestUri!.Host);
        Assert.Equal("/v3/c2c/tradingOrders/books", handler.RequestUri.AbsolutePath);

        var query = QueryString.Parse(handler.RequestUri);
        Assert.Equal(9, query.Count);
        Assert.Equal("VND", query["quoteCurrency"]);
        Assert.Equal("USDT", query["baseCurrency"]);
        Assert.Equal("sell", query["side"]);
        Assert.Equal("all", query["paymentMethod"]);
        Assert.Equal("all", query["userType"]);
        Assert.Equal("false", query["showTrade"]);
        Assert.Equal("false", query["showFollow"]);
        Assert.Equal("false", query["showAlreadyTraded"]);
        Assert.Equal("false", query["isAbleFilter"]);

        var first = result.Orders[0];
        Assert.Equal("261110113501659", first.Id);
        Assert.Equal("a0b46e3264", first.MerchantId);
        Assert.Equal("VũBằng", first.MerchantName);
        Assert.Equal(25799m, first.Price);
        Assert.Equal(27.19m, first.AvailableQuantity);
        Assert.Equal(120000m, first.MinAmount);
        Assert.Equal(120000m, first.MaxAmount);
        Assert.Equal(new[] { "bank" }, first.PaymentMethodIds);
        Assert.Equal(2278, first.TradeCount);
        Assert.Equal(98.95m, first.CompletionRate);
        Assert.True(first.IsVerified);
        Assert.True(first.IsOnline);
        Assert.Equal(2.08m, first.AvgReleaseTimeMinutes);

        var second = result.Orders[1];
        Assert.Equal("261224130833985", second.Id);
        Assert.Equal("6d6ad480e7", second.MerchantId);
        Assert.Equal("Ăn_Bánh_Uống_Sữa", second.MerchantName);
        Assert.Equal(25810.5m, second.Price);
        Assert.Equal(20000m, second.AvailableQuantity);
        Assert.Equal(50000000m, second.MinAmount);
        Assert.Equal(526900000m, second.MaxAmount);
        Assert.Equal(new[] { "bank", "momo" }, second.PaymentMethodIds);
        Assert.Equal(59, second.TradeCount);
        Assert.Equal(100m, second.CompletionRate);
        Assert.False(second.IsVerified);
        Assert.False(second.IsOnline);
        Assert.Null(second.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_BuyTarget_RequestsOkxBuyBook_AndUsesDataBuy()
    {
        using var response = JsonResponse(HttpStatusCode.OK, BuyBookResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new OkxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<OkxP2PCollector>.Instance);

        var result = await collector.CollectAsync(
            CreateExchange(),
            CreateTarget(P2PSide.Buy, pageSize: 10),
            CancellationToken.None);

        var query = QueryString.Parse(handler.RequestUri!);
        Assert.Equal("buy", query["side"]);
        var order = Assert.Single(result.Orders);
        Assert.Equal("261224130833986", order.Id);
        Assert.Equal(26345m, order.Price);
        Assert.Equal(97.85m, order.CompletionRate);
        Assert.Equal(2051, order.TradeCount);
        Assert.True(order.IsVerified);
        Assert.True(order.IsOnline);
        Assert.Equal(1.5m, order.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_ApiErrorCode_ThrowsCollectorException()
    {
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """{"code":10001,"msg":"Invalid parameter","data":{}}""");
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new OkxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<OkxP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Equal(200, exception.HttpStatusCode);
        Assert.Contains("code=10001", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Invalid parameter", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CollectAsync_InvalidCompletedRate_ThrowsCollectorException()
    {
        const string invalidResponse = """
            {
              "code": 0,
              "data": {
                "sell": [
                  {
                    "id": "broken",
                    "publicUserId": "merchant",
                    "nickName": "Merchant",
                    "price": "25800",
                    "availableAmount": "10",
                    "quoteMinAmountPerOrder": "100",
                    "quoteMaxAmountPerOrder": "200",
                    "paymentMethods": ["bank"],
                    "completedOrderQuantity": 1,
                    "completedRate": "1.25"
                  }
                ]
              }
            }
            """;

        using var response = JsonResponse(HttpStatusCode.OK, invalidResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new OkxP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<OkxP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(P2PSide.Sell), CancellationToken.None));

        Assert.Contains("index 0", exception.Message, StringComparison.Ordinal);
        Assert.Contains("completedRate", exception.Message, StringComparison.Ordinal);
    }

    private static ExchangeConfig CreateExchange()
    {
        return new ExchangeConfig
        {
            Name = "OKX",
            Enabled = true,
            BaseUrl = "https://okx.com",
            Endpoint = "/v3/c2c/tradingOrders/books",
            PollingIntervalSeconds = 30,
        };
    }

    private static PollingTarget CreateTarget(P2PSide side = P2PSide.Buy, int pageSize = 10)
    {
        return new PollingTarget
        {
            Exchange = "OKX",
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

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using P2Pulse.Collectors.Bybit;
using P2Pulse.Core.Exceptions;
using P2Pulse.Core.Models;
using P2Pulse.Tests.Support;

namespace P2Pulse.Tests;

public sealed class BybitP2PCollectorTests
{
    private const string SuccessResponse = """
        {
          "ret_code": 0,
          "ret_msg": "SUCCESS",
          "result": {
            "count": 3,
            "items": [
              {
                "id": "2125554446552862720",
                "userId": "290118",
                "nickName": "Bhagya",
                "price": "1.120",
                "lastQuantity": "19176.6632",
                "minAmount": "50.000",
                "maxAmount": "250.000",
                "payments": ["65"],
                "recentOrderNum": 15,
                "recentExecuteRate": 100,
                "authStatus": 1,
                "isOnline": true,
                "avgReleaseTime": "12.5"
              },
              {
                "id": "2132530313975414784",
                "userId": "290119",
                "nickName": "CHECK_THE_TERMS",
                "price": 1.115,
                "lastQuantity": 20000,
                "minAmount": 18000.000,
                "maxAmount": 20000.000,
                "payments": ["118", "14"],
                "recentOrderNum": "20",
                "recentExecuteRate": "98.5",
                "authStatus": "2",
                "isBA": true,
                "isOnline": false
              },
              {
                "id": "2125554446552862721",
                "userId": "290120",
                "nickName": "Regular",
                "price": 1.110,
                "lastQuantity": 1000,
                "minAmount": 10,
                "maxAmount": 100,
                "payments": ["14"],
                "recentOrderNum": 5,
                "recentExecuteRate": 95,
                "authStatus": 2,
                "isBA": false,
                "isOnline": false,
                "avgReleaseTime": 0
              }
            ]
          }
        }
        """;

    [Fact]
    public async Task CollectAsync_SendsPublicRequest_AndMapsResponse()
    {
        using var response = JsonResponse(HttpStatusCode.OK, SuccessResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var factory = new StubHttpClientFactory(client);
        var collector = new BybitP2PCollector(factory, NullLogger<BybitP2PCollector>.Instance);
        var exchange = CreateExchange();
        var target = new PollingTarget
        {
            Exchange = "Bybit",
            TokenId = " usdt ",
            CurrencyId = "vnd",
            Side = P2PSide.Sell,
            PageSize = 25,
        };

        var result = await collector.CollectAsync(exchange, target, CancellationToken.None);

        Assert.Equal(200, result.HttpStatusCode);
        Assert.Equal(3, result.Orders.Count);
        Assert.Equal("P2Pulse:Bybit", factory.RequestedClientName);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal(new Uri("https://api2.bybit.com/fiat/otc/item/online"), handler.RequestUri);
        Assert.Equal(HttpVersion.Version20, handler.RequestVersion);
        Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, handler.VersionPolicy);
        Assert.Equal("application/json", handler.ContentType?.MediaType);

        using var requestJson = JsonDocument.Parse(handler.RequestBody!);
        var root = requestJson.RootElement;
        Assert.Equal(10, root.EnumerateObject().ToArray().Length);
        Assert.Equal(string.Empty, root.GetProperty("userId").GetString());
        Assert.Equal("USDT", root.GetProperty("tokenId").GetString());
        Assert.Equal("VND", root.GetProperty("currencyId").GetString());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("payment").ValueKind);
        Assert.Equal(0, root.GetProperty("payment").GetArrayLength());
        Assert.Equal("1", root.GetProperty("side").GetString());
        Assert.Equal("25", root.GetProperty("size").GetString());
        Assert.Equal("1", root.GetProperty("page").GetString());
        Assert.Equal(string.Empty, root.GetProperty("amount").GetString());
        Assert.False(root.GetProperty("authMaker").GetBoolean());
        Assert.False(root.GetProperty("canTrade").GetBoolean());

        var first = result.Orders[0];
        Assert.Equal("2125554446552862720", first.Id);
        Assert.Equal("290118", first.MerchantId);
        Assert.Equal("Bhagya", first.MerchantName);
        Assert.Equal(1.120m, first.Price);
        Assert.Equal(19176.6632m, first.AvailableQuantity);
        Assert.Equal(50m, first.MinAmount);
        Assert.Equal(250m, first.MaxAmount);
        Assert.Equal(new[] { "65" }, first.PaymentMethodIds);
        Assert.Equal(15, first.TradeCount);
        Assert.Equal(100m, first.CompletionRate);
        Assert.True(first.IsVerified);
        Assert.True(first.IsOnline);
        Assert.Equal(12.5m, first.AvgReleaseTimeMinutes);

        var second = result.Orders[1];
        Assert.Equal("2132530313975414784", second.Id);
        Assert.Equal("290119", second.MerchantId);
        Assert.Equal(1.115m, second.Price);
        Assert.Equal(20000m, second.AvailableQuantity);
        Assert.Equal(new[] { "118", "14" }, second.PaymentMethodIds);
        Assert.Equal(20, second.TradeCount);
        Assert.Equal(98.5m, second.CompletionRate);
        Assert.True(second.IsVerified);
        Assert.False(second.IsOnline);
        Assert.Null(second.AvgReleaseTimeMinutes);

        var third = result.Orders[2];
        Assert.Equal("2125554446552862721", third.Id);
        Assert.False(third.IsVerified);
        Assert.False(third.IsOnline);
        Assert.Null(third.AvgReleaseTimeMinutes);
    }

    [Fact]
    public async Task CollectAsync_NonSuccessHttpStatus_ThrowsCollectorException()
    {
        using var response = JsonResponse((HttpStatusCode)429, """{"ret_msg":"rate limited"}""");
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new BybitP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<BybitP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Equal(429, exception.HttpStatusCode);
        Assert.Contains("HTTP 429", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CollectAsync_ApiErrorCode_ThrowsCollectorException()
    {
        using var response = JsonResponse(
            HttpStatusCode.OK,
            """{"ret_code":10001,"ret_msg":"Request parameter error","result":{}}""");
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new BybitP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<BybitP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Equal(200, exception.HttpStatusCode);
        Assert.Contains("ret_code=10001", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CollectAsync_InvalidAd_DoesNotReturnPartialData()
    {
        const string invalidResponse = """
            {
              "ret_code": 0,
              "ret_msg": "SUCCESS",
              "result": {
                "count": 1,
                "items": [
                  {
                    "id": "broken",
                    "nickName": "Merchant",
                    "price": "0",
                    "lastQuantity": "100",
                    "minAmount": "10",
                    "maxAmount": "20",
                    "recentOrderNum": 1,
                    "recentExecuteRate": 100
                  }
                ]
              }
            }
            """;

        using var response = JsonResponse(HttpStatusCode.OK, invalidResponse);
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(response));
        using var client = new HttpClient(handler);
        var collector = new BybitP2PCollector(
            new StubHttpClientFactory(client),
            NullLogger<BybitP2PCollector>.Instance);

        var exception = await Assert.ThrowsAsync<P2PCollectorException>(
            () => collector.CollectAsync(CreateExchange(), CreateTarget(), CancellationToken.None));

        Assert.Contains("index 0", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Price must be positive", exception.Message, StringComparison.Ordinal);
    }

    private static ExchangeConfig CreateExchange()
    {
        return new ExchangeConfig
        {
            Name = "Bybit",
            Enabled = true,
            BaseUrl = "https://api2.bybit.com/",
            Endpoint = "/fiat/otc/item/online",
            PollingIntervalSeconds = 60,
        };
    }

    private static PollingTarget CreateTarget()
    {
        return new PollingTarget
        {
            Exchange = "Bybit",
            TokenId = "USDT",
            CurrencyId = "VND",
            Side = P2PSide.Buy,
            PageSize = 10,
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

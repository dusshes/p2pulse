using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure;

namespace P2Pulse.Tests;

public sealed class InfrastructureRegistrationTests
{
    [Fact]
    public void AddP2PulseInfrastructure_ConfiguresBrowserHeadersAndSocketsHandler()
    {
        var options = new P2PulseOptions
        {
            Exchanges =
            [
                new ExchangeConfig
                {
                    Name = "Bybit",
                    Enabled = true,
                    BaseUrl = "https://api2.bybit.com",
                    Endpoint = "/fiat/otc/item/online",
                    PollingIntervalSeconds = 60,
                    DefaultHeaders = new Dictionary<string, string>
                    {
                        ["User-Agent"] = "TestBrowser/1.0",
                        ["Accept"] = "application/json",
                        ["Origin"] = "https://www.bybit.com",
                        ["Sec-Fetch-Mode"] = "cors",
                    },
                },
            ],
            Targets = [],
            Output = new OutputOptions
            {
                Directory = "output",
                Mode = OutputMode.LatestOnly,
                LatestFileName = "latest.json",
            },
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddP2PulseInfrastructure(options);
        using var provider = services.BuildServiceProvider();
        var clientName = P2PulseHttpClients.ForExchange("Bybit");

        var factory = provider.GetRequiredService<IHttpClientFactory>();
        using var client = factory.CreateClient(clientName);

        Assert.Equal("TestBrowser/1.0", Assert.Single(client.DefaultRequestHeaders.GetValues("User-Agent")));
        Assert.Equal("application/json", Assert.Single(client.DefaultRequestHeaders.GetValues("Accept")));
        Assert.Equal("https://www.bybit.com", Assert.Single(client.DefaultRequestHeaders.GetValues("Origin")));
        Assert.Equal("cors", Assert.Single(client.DefaultRequestHeaders.GetValues("Sec-Fetch-Mode")));
        Assert.Equal(HttpVersion.Version20, client.DefaultRequestVersion);
        Assert.Equal(HttpVersionPolicy.RequestVersionOrLower, client.DefaultVersionPolicy);
        Assert.Equal(TimeSpan.FromSeconds(15), client.Timeout);

        var handlerFactory = provider.GetRequiredService<IHttpMessageHandlerFactory>();
        using var outerHandler = handlerFactory.CreateHandler(clientName);
        HttpMessageHandler handler = outerHandler;
        while (handler is DelegatingHandler delegatingHandler)
        {
            handler = delegatingHandler.InnerHandler
                ?? throw new InvalidOperationException("Delegating handler has no inner handler.");
        }

        var socketsHandler = Assert.IsType<SocketsHttpHandler>(handler);
        Assert.Equal(DecompressionMethods.All, socketsHandler.AutomaticDecompression);
        Assert.True(socketsHandler.EnableMultipleHttp2Connections);
        Assert.Equal(TimeSpan.FromMinutes(5), socketsHandler.PooledConnectionLifetime);
    }

    [Fact]
    public async Task AddP2PulseInfrastructure_RegistersNoProxyStubAndSink()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddP2PulseInfrastructure(new P2PulseOptions());
        using var provider = services.BuildServiceProvider();

        var proxyProvider = provider.GetRequiredService<IProxyProvider>();
        var orderSink = provider.GetRequiredService<IOrderSink>();

        Assert.IsType<NoProxyProvider>(proxyProvider);
        Assert.Null(await proxyProvider.GetProxyAsync("Bybit"));
        Assert.NotNull(orderSink);
    }
}

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure;
using P2Pulse.Infrastructure.Output;
using P2Pulse.Infrastructure.Payments;
using P2Pulse.Infrastructure.Postgres;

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
        Assert.IsType<JsonFileOrderSink>(orderSink);
        Assert.IsType<PassthroughPaymentMethodNormalizer>(
            provider.GetRequiredService<IPaymentMethodNormalizer>());
    }

    [Fact]
    public void AddP2PulseInfrastructure_WithBothFlags_RegistersCompositeSink()
    {
        var options = CreateSinkOptions(enableJsonFile: true, enablePostgres: true);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddP2PulseInfrastructure(options, "Host=localhost;Port=5433;Database=p2pulse;Username=p2pulse;Password=p2pulse;Timeout=2");
        using var provider = services.BuildServiceProvider();

        var sink = Assert.IsType<CompositeOrderSink>(provider.GetRequiredService<IOrderSink>());

        Assert.Equal(2, sink.Count);
        Assert.NotNull(provider.GetRequiredService<JsonFileOrderSink>());
        Assert.NotNull(provider.GetRequiredService<PostgresOrderSink>());
        Assert.NotNull(provider.GetRequiredService<PostgresSchemaInitializer>());
        Assert.NotNull(provider.GetRequiredService<IPaymentMethodMappingStore>());
        Assert.IsType<PostgresPaymentMethodNormalizer>(
            provider.GetRequiredService<IPaymentMethodNormalizer>());
    }

    [Fact]
    public void AddP2PulseInfrastructure_WithJsonDisabled_RegistersOnlyPostgresSink()
    {
        var options = CreateSinkOptions(enableJsonFile: false, enablePostgres: true);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddP2PulseInfrastructure(options, "Host=localhost;Port=5433;Database=p2pulse;Username=p2pulse;Password=p2pulse;Timeout=2");
        using var provider = services.BuildServiceProvider();

        var sink = provider.GetRequiredService<IOrderSink>();

        Assert.IsType<PostgresOrderSink>(sink);
        Assert.Null(provider.GetService<JsonFileOrderSink>());
    }

    [Fact]
    public void AddP2PulseInfrastructure_PostgresWithoutConnectionString_Throws()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var options = CreateSinkOptions(enableJsonFile: true, enablePostgres: true);

        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddP2PulseInfrastructure(options));

        Assert.Contains("ConnectionStrings:Postgres", exception.Message, StringComparison.Ordinal);
    }

    private static P2PulseOptions CreateSinkOptions(bool enableJsonFile, bool enablePostgres)
    {
        return new P2PulseOptions
        {
            Output = new OutputOptions
            {
                Directory = "output",
                Mode = OutputMode.Timestamped,
                LatestFileName = "latest.json",
                EnableJsonFile = enableJsonFile,
                EnablePostgres = enablePostgres,
            },
        };
    }
}

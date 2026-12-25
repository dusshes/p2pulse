using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure.Output;

namespace P2Pulse.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Регистрирует файловый приёмник, HTTP-клиенты с браузерными заголовками и
    /// стандартный SocketsHttpHandler для каждой включённой площадки.
    /// </summary>
    public static IServiceCollection AddP2PulseInfrastructure(
        this IServiceCollection services,
        P2PulseOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IProxyProvider, NoProxyProvider>();
        services.AddSingleton<IOrderSink>(_ => new JsonFileOrderSink(options.Output));
        services.AddHttpClient();

        foreach (var exchange in options.Exchanges.Where(static exchange => exchange.Enabled))
        {
            var clientName = P2PulseHttpClients.ForExchange(exchange.Name);
            var exchangeName = exchange.Name;

            services
                .AddHttpClient(clientName, client =>
                {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    client.DefaultRequestVersion = HttpVersion.Version20;
                    client.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
                    client.DefaultRequestHeaders.ExpectContinue = false;

                    foreach (var (name, value) in exchange.DefaultHeaders)
                    {
                        if (string.IsNullOrWhiteSpace(name)
                            || !client.DefaultRequestHeaders.TryAddWithoutValidation(name, value))
                        {
                            throw new InvalidOperationException(
                                $"Header '{name}' from exchange '{exchangeName}' cannot be added to HttpClient.");
                        }
                    }
                })
                .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler
                {
                    AutomaticDecompression = DecompressionMethods.All,
                    EnableMultipleHttp2Connections = true,
                    ConnectTimeout = TimeSpan.FromSeconds(10),
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                    PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
                });
        }

        return services;
    }
}

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure.Output;
using P2Pulse.Infrastructure.Payments;
using P2Pulse.Infrastructure.Postgres;

namespace P2Pulse.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Регистрирует файловый приёмник, HTTP-клиенты с браузерными заголовками и
    /// стандартный SocketsHttpHandler для каждой включённой площадки.
    /// </summary>
    public static IServiceCollection AddP2PulseInfrastructure(
        this IServiceCollection services,
        P2PulseOptions options,
        string? postgresConnectionString = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IProxyProvider, NoProxyProvider>();
        services.AddHttpClient();

        if (options.Output.EnableJsonFile)
        {
            services.AddSingleton(_ => new JsonFileOrderSink(options.Output));
        }

        if (options.Output.EnablePostgres)
        {
            if (string.IsNullOrWhiteSpace(postgresConnectionString))
            {
                throw new InvalidOperationException(
                    "ConnectionStrings:Postgres must be configured when Output.EnablePostgres is true.");
            }

            var connectionString = postgresConnectionString.Trim();
            services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
            services.AddSingleton<PostgresOrderSink>();
            services.AddSingleton<PostgresSchemaInitializer>();
            services.AddSingleton<IPaymentMethodMappingStore, PostgresPaymentMethodMappingStore>();
            services.AddSingleton<PostgresPaymentMethodNormalizer>();
            services.AddSingleton<IPaymentMethodNormalizer>(serviceProvider =>
                serviceProvider.GetRequiredService<PostgresPaymentMethodNormalizer>());
        }
        else
        {
            services.AddSingleton<IPaymentMethodNormalizer, PassthroughPaymentMethodNormalizer>();
        }

        services.AddSingleton<IOrderSink>(serviceProvider =>
        {
            var sinks = new List<IOrderSink>(2);
            if (options.Output.EnableJsonFile)
            {
                sinks.Add(serviceProvider.GetRequiredService<JsonFileOrderSink>());
            }

            if (options.Output.EnablePostgres)
            {
                sinks.Add(serviceProvider.GetRequiredService<PostgresOrderSink>());
            }

            return sinks.Count switch
            {
                0 => throw new InvalidOperationException(
                    "At least one of Output.EnableJsonFile and Output.EnablePostgres must be true."),
                1 => sinks[0],
                _ => new CompositeOrderSink(sinks),
            };
        });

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

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using P2Pulse.Infrastructure.Postgres;

namespace P2Pulse.Worker;

/// <summary>
/// Создаёт таблицу active_orders и индексы до запуска первого опроса или one-shot цикла.
/// </summary>
public sealed class PostgresInitializationService(
    PostgresSchemaInitializer schemaInitializer,
    ILogger<PostgresInitializationService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            logger.LogInformation("Initializing PostgreSQL schema...");
            await schemaInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "PostgreSQL schema initialization failed.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

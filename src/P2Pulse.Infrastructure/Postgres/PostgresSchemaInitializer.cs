using System.Text;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace P2Pulse.Infrastructure.Postgres;

/// <summary>
/// Идемпотентно применяет встроенный SQL-скрипт инициализации. Вызывается один раз
/// при старте приложения до первого опроса, если Output.EnablePostgres = true.
/// </summary>
public sealed class PostgresSchemaInitializer(
    NpgsqlDataSource dataSource,
    ILogger<PostgresSchemaInitializer> logger)
{
    private const string SchemaResourceName = "P2Pulse.Infrastructure.Postgres.Sql.init.sql";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized)
            {
                return;
            }

            var schemaSql = await LoadSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new NpgsqlCommand(schemaSql, connection);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

            _initialized = true;
            logger.LogInformation(
                "PostgreSQL schema initialized: tables active_orders, payment_method_mappings and system_state are ready.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<string> LoadSchemaAsync(CancellationToken cancellationToken)
    {
        await using var stream = typeof(PostgresSchemaInitializer).Assembly
            .GetManifestResourceStream(SchemaResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded PostgreSQL schema resource '{SchemaResourceName}' was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }
}

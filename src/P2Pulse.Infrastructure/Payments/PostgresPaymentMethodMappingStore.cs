using System.Data;
using Dapper;
using Npgsql;

namespace P2Pulse.Infrastructure.Payments;

/// <summary>PostgreSQL-хранилище payment_method_mappings и system_state.</summary>
public sealed class PostgresPaymentMethodMappingStore(NpgsqlDataSource dataSource) : IPaymentMethodMappingStore
{
    private const string LoadAllSql = """
        SELECT
            exchange AS "Exchange",
            raw_code AS "RawCode",
            raw_name AS "RawName",
            canonical_code AS "CanonicalCode",
            is_mapped AS "IsMapped"
        FROM payment_method_mappings;
        """;

    private const string InsertUnknownSql = """
        INSERT INTO payment_method_mappings (exchange, raw_code, canonical_code, is_mapped)
        VALUES (@exchange, @raw_code, @canonical_code, FALSE)
        ON CONFLICT (exchange, raw_code) DO NOTHING
        RETURNING canonical_code;
        """;

    private const string SelectCanonicalSql = """
        SELECT canonical_code
        FROM payment_method_mappings
        WHERE exchange = @exchange AND raw_code = @raw_code;
        """;

    private const string UpsertSql = """
        INSERT INTO payment_method_mappings (exchange, raw_code, raw_name, canonical_code, is_mapped)
        VALUES (@exchange, @raw_code, @raw_name, @canonical_code, @is_mapped)
        ON CONFLICT (exchange, raw_code) DO UPDATE SET
            raw_name = EXCLUDED.raw_name,
            canonical_code = CASE
                WHEN payment_method_mappings.is_mapped = FALSE
                    THEN EXCLUDED.canonical_code
                ELSE payment_method_mappings.canonical_code
            END,
            is_mapped = CASE
                WHEN payment_method_mappings.is_mapped = FALSE
                    THEN EXCLUDED.is_mapped
                ELSE payment_method_mappings.is_mapped
            END
        RETURNING (xmax = 0) AS inserted;
        """;

    private const string GetStateSql = """
        SELECT value FROM system_state WHERE "key" = @key;
        """;

    private const string SetStateSql = """
        INSERT INTO system_state ("key", value, updated_at)
        VALUES (@key, @value, NOW())
        ON CONFLICT ("key") DO UPDATE SET
            value = EXCLUDED.value,
            updated_at = NOW();
        """;

    private readonly NpgsqlDataSource _dataSource = dataSource
        ?? throw new ArgumentNullException(nameof(dataSource));

    public async Task<IReadOnlyList<PaymentMethodMapping>> LoadAllAsync(CancellationToken ct = default)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        var rows = await connection
            .QueryAsync<MappingRow>(new CommandDefinition(LoadAllSql, cancellationToken: ct))
            .ConfigureAwait(false);
        return rows
            .Select(static row => new PaymentMethodMapping(
                row.Exchange,
                row.RawCode,
                row.RawName,
                row.CanonicalCode,
                row.IsMapped))
            .ToArray();
    }

    public async Task<string> InsertUnknownAsync(
        string exchange,
        string rawCode,
        string temporaryCanonicalCode,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentException.ThrowIfNullOrWhiteSpace(rawCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(temporaryCanonicalCode);

        await using var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        var parameters = new { exchange, raw_code = rawCode, canonical_code = temporaryCanonicalCode };
        var inserted = await connection
            .QuerySingleOrDefaultAsync<string?>(new CommandDefinition(InsertUnknownSql, parameters, cancellationToken: ct))
            .ConfigureAwait(false);
        if (inserted is not null)
        {
            return inserted;
        }

        return await connection
            .QuerySingleAsync<string>(new CommandDefinition(
                SelectCanonicalSql,
                new { exchange, raw_code = rawCode },
                cancellationToken: ct))
            .ConfigureAwait(false);
    }

    public async Task<PaymentMethodUpsertResult> UpsertAsync(
        IReadOnlyList<PaymentMethodMapping> mappings,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mappings);
        if (mappings.Count == 0)
        {
            return new PaymentMethodUpsertResult(0, 0, 0, 0);
        }

        await using var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        var inserted = 0;
        foreach (var mapping in mappings)
        {
            var parameters = new DynamicParameters();
            parameters.Add("exchange", mapping.Exchange, DbType.String, ParameterDirection.Input, 32);
            parameters.Add("raw_code", mapping.RawCode, DbType.String, ParameterDirection.Input, 128);
            parameters.Add("raw_name", mapping.RawName, DbType.String, ParameterDirection.Input, 256);
            parameters.Add("canonical_code", mapping.CanonicalCode, DbType.String, ParameterDirection.Input, 64);
            parameters.Add("is_mapped", mapping.IsMapped, DbType.Boolean);
            if (await connection
                    .QuerySingleAsync<bool>(new CommandDefinition(UpsertSql, parameters, transaction, cancellationToken: ct))
                    .ConfigureAwait(false))
            {
                inserted++;
            }
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return new PaymentMethodUpsertResult(
            mappings.Count,
            inserted,
            mappings.Count - inserted,
            mappings.Count(static mapping => mapping.IsMapped));
    }

    public async Task<string?> GetSystemStateAsync(string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        await using var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        return await connection
            .QuerySingleOrDefaultAsync<string?>(new CommandDefinition(GetStateSql, new { key }, cancellationToken: ct))
            .ConfigureAwait(false);
    }

    public async Task SetSystemStateAsync(string key, string value, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        await using var connection = await _dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await connection
            .ExecuteAsync(new CommandDefinition(SetStateSql, new { key, value }, cancellationToken: ct))
            .ConfigureAwait(false);
    }

    private sealed class MappingRow
    {
        public string Exchange { get; set; } = string.Empty;

        public string RawCode { get; set; } = string.Empty;

        public string? RawName { get; set; }

        public string CanonicalCode { get; set; } = string.Empty;

        public bool IsMapped { get; set; }
    }
}

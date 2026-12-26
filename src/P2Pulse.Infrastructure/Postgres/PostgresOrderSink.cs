using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Models;

namespace P2Pulse.Infrastructure.Postgres;

/// <summary>
/// Сохраняет активные объявления в PostgreSQL. Upsert и деактивация пропавших
/// объявлений выполняются в одной транзакции на снимок стакана.
/// </summary>
public sealed class PostgresOrderSink(
    NpgsqlDataSource dataSource,
    ILogger<PostgresOrderSink> logger) : IOrderSink
{
    private const string UpsertSql = """
        WITH incoming AS (
            SELECT *
            FROM jsonb_to_recordset(CAST(@orders AS jsonb)) AS item(
                external_order_id text,
                merchant_id text,
                merchant_name text,
                price numeric,
                available_amount numeric,
                min_limit numeric,
                max_limit numeric,
                payment_methods jsonb,
                orders_count integer,
                completion_rate numeric,
                is_verified boolean,
                is_online boolean,
                avg_release_time_minutes numeric
            )
        )
        INSERT INTO active_orders (
            exchange,
            external_order_id,
            token_id,
            currency_id,
            side,
            merchant_id,
            merchant_name,
            price,
            available_amount,
            min_limit,
            max_limit,
            payment_methods,
            orders_count,
            completion_rate,
            is_verified,
            is_online,
            avg_release_time_minutes,
            is_active,
            first_seen_at,
            last_seen_at
        )
        SELECT
            @exchange,
            item.external_order_id,
            @token_id,
            @currency_id,
            @side,
            item.merchant_id,
            item.merchant_name,
            item.price,
            item.available_amount,
            item.min_limit,
            item.max_limit,
            item.payment_methods,
            item.orders_count,
            item.completion_rate,
            item.is_verified,
            item.is_online,
            item.avg_release_time_minutes,
            TRUE,
            NOW(),
            NOW()
        FROM incoming AS item
        ON CONFLICT (exchange, external_order_id) DO UPDATE SET
            token_id = EXCLUDED.token_id,
            currency_id = EXCLUDED.currency_id,
            side = EXCLUDED.side,
            merchant_id = EXCLUDED.merchant_id,
            merchant_name = EXCLUDED.merchant_name,
            price = EXCLUDED.price,
            available_amount = EXCLUDED.available_amount,
            min_limit = EXCLUDED.min_limit,
            max_limit = EXCLUDED.max_limit,
            payment_methods = EXCLUDED.payment_methods,
            orders_count = EXCLUDED.orders_count,
            completion_rate = EXCLUDED.completion_rate,
            is_verified = EXCLUDED.is_verified,
            is_online = EXCLUDED.is_online,
            avg_release_time_minutes = EXCLUDED.avg_release_time_minutes,
            is_active = TRUE,
            last_seen_at = NOW()
        RETURNING (xmax = 0) AS inserted;
        """;

    private const string DeactivateMissingSql = """
        UPDATE active_orders
        SET is_active = FALSE
        WHERE exchange = @exchange
          AND token_id = @token_id
          AND currency_id = @currency_id
          AND side = @side
          AND is_active = TRUE
          AND external_order_id::text <> ALL(@seen_order_ids);
        """;

    private const string DeactivateAllSql = """
        UPDATE active_orders
        SET is_active = FALSE
        WHERE exchange = @exchange
          AND token_id = @token_id
          AND currency_id = @currency_id
          AND side = @side
          AND is_active = TRUE;
        """;

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly NpgsqlDataSource _dataSource = dataSource
        ?? throw new ArgumentNullException(nameof(dataSource));
    private readonly ILogger<PostgresOrderSink> _logger = logger
        ?? throw new ArgumentNullException(nameof(logger));

    public async Task<string> SaveAsync(OrderBookSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var stopwatch = Stopwatch.StartNew();
        var sideCode = ((int)snapshot.Side).ToString(CultureInfo.InvariantCulture);
        var orders = snapshot.Orders
            .DistinctBy(static order => order.Id, StringComparer.Ordinal)
            .ToArray();
        var rows = orders
            .Select(static order => new PostgresOrderRow
            {
                ExternalOrderId = order.Id,
                MerchantId = order.MerchantId,
                MerchantName = order.MerchantName,
                Price = order.Price,
                AvailableAmount = order.AvailableQuantity,
                MinLimit = order.MinAmount,
                MaxLimit = order.MaxAmount,
                PaymentMethods = order.PaymentMethodIds.ToArray(),
                OrdersCount = order.TradeCount,
                CompletionRate = order.CompletionRate,
                IsVerified = order.IsVerified,
                IsOnline = order.IsOnline,
                AvgReleaseTimeMinutes = order.AvgReleaseTimeMinutes,
            })
            .ToArray();
        var ordersJson = JsonSerializer.Serialize(rows, SerializerOptions);

        var bookParameters = new
        {
            exchange = snapshot.Exchange,
            token_id = snapshot.TokenId,
            currency_id = snapshot.CurrencyId,
            side = sideCode,
        };

        try
        {
            await using var connection = await _dataSource
                .OpenConnectionAsync(cancellationToken)
                .ConfigureAwait(false);
            await using var transaction = await connection
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);

            var insertedFlags = rows.Length == 0
                ? Array.Empty<bool>()
                : (await connection.QueryAsync<bool>(new CommandDefinition(
                        UpsertSql,
                        new { exchange = snapshot.Exchange, token_id = snapshot.TokenId, currency_id = snapshot.CurrencyId, side = sideCode, orders = ordersJson },
                        transaction,
                        cancellationToken: cancellationToken))
                    .ConfigureAwait(false))
                .ToArray();
            var inserted = insertedFlags.Count(static isInserted => isInserted);
            var updated = insertedFlags.Length - inserted;

            var expired = rows.Length == 0
                ? await connection.ExecuteAsync(new CommandDefinition(
                        DeactivateAllSql,
                        bookParameters,
                        transaction,
                        cancellationToken: cancellationToken))
                    .ConfigureAwait(false)
                : await connection.ExecuteAsync(new CommandDefinition(
                        DeactivateMissingSql,
                        new
                        {
                            exchange = snapshot.Exchange,
                            token_id = snapshot.TokenId,
                            currency_id = snapshot.CurrencyId,
                            side = sideCode,
                            seen_order_ids = rows.Select(static row => row.ExternalOrderId).ToArray(),
                        },
                        transaction,
                        cancellationToken: cancellationToken))
                    .ConfigureAwait(false);

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();

            _logger.LogInformation(
                "PostgreSQL snapshot {Exchange} {TokenId}/{CurrencyId} side={Side}: " +
                "inserted={Inserted}, updated={Updated}, deactivated={Deactivated}, elapsedMs={ElapsedMs:F1}",
                snapshot.Exchange,
                snapshot.TokenId,
                snapshot.CurrencyId,
                sideCode,
                inserted,
                updated,
                expired,
                stopwatch.Elapsed.TotalMilliseconds);

            return FormattableString.Invariant(
                $"postgres:active_orders[{snapshot.Exchange} {snapshot.TokenId}/{snapshot.CurrencyId} side={sideCode}]");
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "PostgreSQL snapshot write failed for {Exchange} {TokenId}/{CurrencyId} side={Side} " +
                "after {ElapsedMs:F1} ms.",
                snapshot.Exchange,
                snapshot.TokenId,
                snapshot.CurrencyId,
                sideCode,
                stopwatch.Elapsed.TotalMilliseconds);
            throw;
        }
    }
}

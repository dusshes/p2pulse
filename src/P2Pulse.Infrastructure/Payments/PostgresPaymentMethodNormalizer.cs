using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using P2Pulse.Core.Abstractions;

namespace P2Pulse.Infrastructure.Payments;

/// <summary>
/// Нормализует способы оплаты через payment_method_mappings. Держит кеш в памяти,
/// перечитывает его раз в 60 секунд и автоматически создаёт неизвестные коды.
/// </summary>
public sealed class PostgresPaymentMethodNormalizer(
    IPaymentMethodMappingStore store,
    TimeProvider timeProvider,
    ILogger<PostgresPaymentMethodNormalizer> logger) : IPaymentMethodNormalizer
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(60);

    private readonly IPaymentMethodMappingStore _store = store
        ?? throw new ArgumentNullException(nameof(store));
    private readonly TimeProvider _timeProvider = timeProvider
        ?? throw new ArgumentNullException(nameof(timeProvider));
    private readonly ILogger<PostgresPaymentMethodNormalizer> _logger = logger
        ?? throw new ArgumentNullException(nameof(logger));
    private readonly ConcurrentDictionary<(string Exchange, string RawCode), string> _cache = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset? _lastRefreshAt;

    public async ValueTask<IReadOnlyList<string>> NormalizeAsync(
        string exchange,
        IEnumerable<string> rawMethodIds,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exchange);
        ArgumentNullException.ThrowIfNull(rawMethodIds);

        var exchangeName = exchange.Trim();
        var rawIds = rawMethodIds.ToArray();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await RefreshIfNeededLockedAsync(ct).ConfigureAwait(false);

            var result = new List<string>(rawIds.Length);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rawMethodId in rawIds)
            {
                if (string.IsNullOrWhiteSpace(rawMethodId))
                {
                    continue;
                }

                var rawCode = rawMethodId.Trim();
                var key = (NormalizeKey(exchangeName), NormalizeKey(rawCode));
                if (!_cache.TryGetValue(key, out var canonicalCode))
                {
                    var temporaryCanonicalCode =
                        CanonicalPaymentCodeBuilder.BuildTechnicalCode(exchangeName, rawCode);
                    canonicalCode = await _store
                        .InsertUnknownAsync(exchangeName, rawCode, temporaryCanonicalCode, ct)
                        .ConfigureAwait(false);
                    canonicalCode = string.IsNullOrWhiteSpace(canonicalCode)
                        ? temporaryCanonicalCode
                        : canonicalCode.Trim().ToUpperInvariant();
                    _cache[key] = canonicalCode;
                    _logger.LogInformation(
                        "Payment method mapping auto-created: {Exchange}/{RawCode} -> {CanonicalCode}.",
                        exchangeName,
                        rawCode,
                        canonicalCode);
                }

                var normalized = canonicalCode.Trim().ToUpperInvariant();
                if (seen.Add(normalized))
                {
                    result.Add(normalized);
                }
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Принудительно перечитывает кеш из БД (например, после суточной синхронизации).</summary>
    public async ValueTask RefreshAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await LoadCacheLockedAsync(ct).ConfigureAwait(false);
            _lastRefreshAt = _timeProvider.GetUtcNow();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask RefreshIfNeededLockedAsync(CancellationToken ct)
    {
        var now = _timeProvider.GetUtcNow();
        if (_lastRefreshAt is { } lastRefreshAt && now - lastRefreshAt < CacheLifetime)
        {
            return;
        }

        await LoadCacheLockedAsync(ct).ConfigureAwait(false);
        _lastRefreshAt = now;
    }

    private async ValueTask LoadCacheLockedAsync(CancellationToken ct)
    {
        var mappings = await _store.LoadAllAsync(ct).ConfigureAwait(false);
        _cache.Clear();
        foreach (var mapping in mappings)
        {
            if (string.IsNullOrWhiteSpace(mapping.Exchange)
                || string.IsNullOrWhiteSpace(mapping.RawCode)
                || string.IsNullOrWhiteSpace(mapping.CanonicalCode))
            {
                continue;
            }

            var key = (NormalizeKey(mapping.Exchange), NormalizeKey(mapping.RawCode));
            _cache[key] = mapping.CanonicalCode.Trim().ToUpperInvariant();
        }

        _logger.LogDebug("Payment method cache refreshed: {MappingCount} mappings.", _cache.Count);
    }

    private static string NormalizeKey(string value)
    {
        return value.Trim().ToUpperInvariant();
    }
}

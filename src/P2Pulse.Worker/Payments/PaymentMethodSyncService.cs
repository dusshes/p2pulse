using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using P2Pulse.Core.Http;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure.Payments;

namespace P2Pulse.Worker.Payments;

/// <summary>
/// Раз в календарные сутки (в 00:05 UTC) обновляет справочники способов оплаты
/// и сохраняет их в payment_method_mappings. При старте сначала проверяет,
/// не выполнена ли синхронизация уже сегодня.
/// </summary>
public sealed class PaymentMethodSyncService : BackgroundService
{
    public const string LastSyncDateStateKey = "payment_methods_last_sync_date";

    private const string DateFormat = "yyyy-MM-dd";

    private readonly P2PulseOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IPaymentMethodMappingStore _mappingStore;
    private readonly PostgresPaymentMethodNormalizer _normalizer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PaymentMethodSyncService> _logger;

    public PaymentMethodSyncService(
        IOptions<P2PulseOptions> options,
        IHttpClientFactory httpClientFactory,
        IPaymentMethodMappingStore mappingStore,
        PostgresPaymentMethodNormalizer normalizer,
        TimeProvider timeProvider,
        ILogger<PaymentMethodSyncService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(mappingStore);
        ArgumentNullException.ThrowIfNull(normalizer);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _mappingStore = mappingStore;
        _normalizer = normalizer;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await ReconcileUnmappedCodesAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Payment method canonical code reconciliation at startup failed.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = _timeProvider.GetUtcNow();
                var today = now.ToString(DateFormat, CultureInfo.InvariantCulture);
                var lastSyncDate = await _mappingStore
                    .GetSystemStateAsync(LastSyncDateStateKey, stoppingToken)
                    .ConfigureAwait(false);
                if (string.Equals(lastSyncDate, today, StringComparison.Ordinal))
                {
                    _logger.LogInformation(
                        "Payment methods sync skipped for {Date}: already completed.",
                        today);
                }
                else
                {
                    await SyncAllAsync(today, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Payment methods sync iteration failed.");
            }

            var nextRun = GetNextScheduledRunUtc(_timeProvider.GetUtcNow());
            var delay = nextRun - _timeProvider.GetUtcNow();
            _logger.LogInformation(
                "Next payment methods sync scheduled at {NextRun:o} (in {Delay}).",
                nextRun,
                delay);
            try
            {
                using var timer = new PeriodicTimer(delay, _timeProvider);
                if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    /// <summary>
    /// При старте пересчитывает canonical_code для уже существующих неразмеченных
    /// строк с известным raw_name и сразу обновляет кеш нормализатора.
    /// </summary>
    private async Task ReconcileUnmappedCodesAsync(CancellationToken cancellationToken)
    {
        var mappings = await _mappingStore.LoadAllAsync(cancellationToken).ConfigureAwait(false);
        var updates = new List<PaymentMethodMapping>();
        foreach (var mapping in mappings)
        {
            if (mapping.IsMapped || string.IsNullOrWhiteSpace(mapping.RawName))
            {
                continue;
            }

            var generated = CanonicalPaymentCodeBuilder.Build(
                mapping.Exchange,
                mapping.RawCode,
                mapping.RawName);
            if (!string.Equals(generated.Code, mapping.CanonicalCode, StringComparison.Ordinal)
                || generated.IsMapped != mapping.IsMapped)
            {
                updates.Add(mapping with
                {
                    CanonicalCode = generated.Code,
                    IsMapped = generated.IsMapped,
                });
            }
        }

        if (updates.Count > 0)
        {
            var result = await _mappingStore
                .UpsertAsync(updates, cancellationToken)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Payment method canonical codes reconciled at startup: recalculated={Recalculated}, " +
                "newlyMapped={NewlyMapped}, inserted={Inserted}.",
                result.Processed,
                result.Mapped,
                result.Inserted);
        }
        else
        {
            _logger.LogDebug("Payment method canonical codes reconciled at startup: no changes.");
        }

        await _normalizer.RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Возвращает ближайшие 00:05 UTC строго после переданного момента.</summary>
    public static DateTimeOffset GetNextScheduledRunUtc(DateTimeOffset now)
    {
        var utc = now.ToUniversalTime();
        var next = new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, 5, 0, TimeSpan.Zero);
        return next <= utc ? next.AddDays(1) : next;
    }

    private async Task SyncAllAsync(string syncDate, CancellationToken cancellationToken)
    {
        var exchanges = _options.Exchanges.Where(static exchange => exchange.Enabled).ToArray();
        var successfulExchanges = 0;
        var totalLoaded = 0;
        var totalInserted = 0;
        var totalUpdated = 0;
        var totalMapped = 0;

        foreach (var exchange in exchanges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var entries = await FetchDirectoryAsync(exchange, cancellationToken).ConfigureAwait(false);
                if (entries.Count == 0)
                {
                    throw new InvalidDataException(
                        $"Exchange '{exchange.Name}' returned an empty payment method directory.");
                }

                var mappings = entries
                    .Select(entry => PaymentMethodAutoMapper.FromDirectoryEntry(exchange.Name, entry))
                    .ToArray();
                var result = await _mappingStore
                    .UpsertAsync(mappings, cancellationToken)
                    .ConfigureAwait(false);

                successfulExchanges++;
                totalLoaded += result.Processed;
                totalInserted += result.Inserted;
                totalUpdated += result.Updated;
                totalMapped += result.Mapped;
                _logger.LogInformation(
                    "Payment methods sync {Exchange}: loaded={Loaded}, autoMapped={AutoMapped}, " +
                    "inserted={Inserted}, updated={Updated}.",
                    exchange.Name,
                    result.Processed,
                    result.Mapped,
                    result.Inserted,
                    result.Updated);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(
                    exception,
                    "Payment methods sync for {Exchange} failed; continuing with other exchanges.",
                    exchange.Name);
            }
        }

        if (successfulExchanges == 0)
        {
            _logger.LogWarning(
                "Payment methods sync finished with no successful exchanges; " +
                "last sync date was not updated.");
            return;
        }

        try
        {
            await _mappingStore
                .SetSystemStateAsync(LastSyncDateStateKey, syncDate, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to persist the payment methods last sync date.");
        }

        try
        {
            await _normalizer.RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Payment method normalizer cache refresh after sync failed.");
        }

        _logger.LogInformation(
            "Payment methods sync completed: exchanges={SuccessCount}/{EnabledCount}, " +
            "loaded={Loaded}, autoMapped={AutoMapped}, inserted={Inserted}, updated={Updated}, date={Date}.",
            successfulExchanges,
            exchanges.Length,
            totalLoaded,
            totalMapped,
            totalInserted,
            totalUpdated,
            syncDate);
    }

    private async Task<IReadOnlyList<PaymentMethodDirectoryEntry>> FetchDirectoryAsync(
        ExchangeConfig exchange,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(P2PulseHttpClients.ForExchange(exchange.Name));
        return exchange.Name.Trim().ToUpperInvariant() switch
        {
            "BYBIT" => await FetchBybitAsync(client, exchange, cancellationToken).ConfigureAwait(false),
            "OKX" => await FetchOkxAsync(client, exchange, cancellationToken).ConfigureAwait(false),
            "HTX" => await FetchSimpleGetAsync(
                    client,
                    exchange,
                    "/-/x/otc/v1/data/config-list?type=pay",
                    PaymentMethodDirectoryParser.ParseHtx,
                    cancellationToken)
                .ConfigureAwait(false),
            "MEXC" => await FetchSimpleGetAsync(
                    client,
                    exchange,
                    "/api/platform/p2p/api/payment/method",
                    PaymentMethodDirectoryParser.ParseMexc,
                    cancellationToken)
                .ConfigureAwait(false),
            _ => throw new NotSupportedException(
                $"Payment method directory sync is not implemented for exchange '{exchange.Name}'."),
        };
    }

    private async Task<IReadOnlyList<PaymentMethodDirectoryEntry>> FetchBybitAsync(
        HttpClient client,
        ExchangeConfig exchange,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            BuildExchangeUri(exchange, "/fiat/otc/configuration/queryAllPaymentList"))
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        var responseBody = await SendAsync(client, request, exchange.Name, cancellationToken).ConfigureAwait(false);
        return PaymentMethodDirectoryParser.ParseBybit(responseBody);
    }

    private async Task<IReadOnlyList<PaymentMethodDirectoryEntry>> FetchOkxAsync(
        HttpClient client,
        ExchangeConfig exchange,
        CancellationToken cancellationToken)
    {
        var currencies = _options.Targets
            .Where(target => string.Equals(target.Exchange, exchange.Name, StringComparison.OrdinalIgnoreCase))
            .Select(static target => target.CurrencyId.Trim().ToUpperInvariant())
            .Where(static currency => currency.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (currencies.Length == 0)
        {
            currencies = ["VND"];
        }

        var entries = new List<PaymentMethodDirectoryEntry>();
        foreach (var currency in currencies)
        {
            var path = "/v3/c2c/configs/receipt/templates?quoteCurrency=" + Uri.EscapeDataString(currency);
            using var request = new HttpRequestMessage(HttpMethod.Get, BuildExchangeUri(exchange, path))
            {
                Version = HttpVersion.Version20,
                VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
            };
            var responseBody = await SendAsync(client, request, exchange.Name, cancellationToken).ConfigureAwait(false);
            entries.AddRange(PaymentMethodDirectoryParser.ParseOkx(responseBody));
        }

        return DeduplicateEntries(entries);
    }

    private async Task<IReadOnlyList<PaymentMethodDirectoryEntry>> FetchSimpleGetAsync(
        HttpClient client,
        ExchangeConfig exchange,
        string path,
        Func<string, IReadOnlyList<PaymentMethodDirectoryEntry>> parser,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BuildExchangeUri(exchange, path))
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        var responseBody = await SendAsync(client, request, exchange.Name, cancellationToken).ConfigureAwait(false);
        return parser(responseBody);
    }

    private static async Task<string> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        string exchangeName,
        CancellationToken cancellationToken)
    {
        using var response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"Payment method directory request to {exchangeName} returned HTTP " +
                $"{(int)response.StatusCode} ({response.ReasonPhrase}).",
                null,
                response.StatusCode);
        }

        return responseBody;
    }

    private static Uri BuildExchangeUri(ExchangeConfig exchange, string relativePath)
    {
        var baseUrl = exchange.BaseUrl.TrimEnd('/');
        return new Uri(baseUrl + relativePath, UriKind.Absolute);
    }

    private static IReadOnlyList<PaymentMethodDirectoryEntry> DeduplicateEntries(
        IReadOnlyList<PaymentMethodDirectoryEntry> entries)
    {
        var result = new List<PaymentMethodDirectoryEntry>(entries.Count);
        var indexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (indexes.TryGetValue(entry.RawCode, out var index))
            {
                var existing = result[index];
                if (existing.RawName is null && entry.RawName is not null)
                {
                    result[index] = existing with { RawName = entry.RawName };
                }

                continue;
            }

            indexes.Add(entry.RawCode, result.Count);
            result.Add(entry);
        }

        return result;
    }
}

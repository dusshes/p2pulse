using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Models;

namespace P2Pulse.Worker;

public sealed record PollingWorkItem(
    ExchangeConfig Exchange,
    PollingTarget Target,
    IP2PCollector Collector);

/// <summary>
/// Прикладной сервис одного цикла опроса: вызывает коллектор, строит снимок,
/// передаёт его в IOrderSink и логирует результат. Сетевые ошибки не покидают PollAsync.
/// </summary>
public sealed class P2PulsePoller
{
    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private const string PriceFormat = "0.##########";

    private readonly P2PulseOptions _options;
    private readonly IOrderSink _sink;
    private readonly IPaymentMethodNormalizer _paymentMethodNormalizer;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<P2PulsePoller> _logger;
    private readonly Dictionary<string, IP2PCollector> _collectors;

    public P2PulsePoller(
        IOptions<P2PulseOptions> options,
        IEnumerable<IP2PCollector> collectors,
        IOrderSink sink,
        IPaymentMethodNormalizer paymentMethodNormalizer,
        TimeProvider timeProvider,
        ILogger<P2PulsePoller> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(collectors);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(paymentMethodNormalizer);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _options = options.Value;
        _sink = sink;
        _paymentMethodNormalizer = paymentMethodNormalizer;
        _timeProvider = timeProvider;
        _logger = logger;
        _collectors = new Dictionary<string, IP2PCollector>(StringComparer.OrdinalIgnoreCase);

        foreach (var collector in collectors)
        {
            if (!_collectors.TryAdd(collector.ExchangeName, collector))
            {
                throw new InvalidOperationException(
                    $"More than one IP2PCollector is registered for exchange '{collector.ExchangeName}'.");
            }
        }
    }

    /// <summary>Сопоставляет включённые цели с конфигурацией бирж и зарегистрированными коллекторами.</summary>
    public IReadOnlyList<PollingWorkItem> GetWorkItems()
    {
        var enabledExchanges = _options.Exchanges
            .Where(static exchange => exchange.Enabled)
            .ToDictionary(static exchange => exchange.Name, StringComparer.OrdinalIgnoreCase);
        var workItems = new List<PollingWorkItem>(_options.Targets.Count);

        foreach (var target in _options.Targets)
        {
            if (!enabledExchanges.TryGetValue(target.Exchange, out var exchange))
            {
                throw new InvalidOperationException(
                    $"Target '{target.Exchange} {target.TokenId}/{target.CurrencyId}' references " +
                    "an unknown or disabled exchange.");
            }

            if (!_collectors.TryGetValue(exchange.Name, out var collector))
            {
                throw new InvalidOperationException(
                    $"No IP2PCollector is registered for enabled exchange '{exchange.Name}'.");
            }

            workItems.Add(new PollingWorkItem(exchange, target, collector));
        }

        return workItems;
    }

    /// <summary>Выполняет один цикл по всем активным целям последовательно.</summary>
    public async Task<int> PollAllOnceAsync(CancellationToken cancellationToken)
    {
        var failedPolls = 0;
        foreach (var workItem in GetWorkItems())
        {
            if (!await PollAsync(workItem, cancellationToken).ConfigureAwait(false))
            {
                failedPolls++;
            }
        }

        return failedPolls;
    }

    /// <summary>Опрашивает одну цель. Возвращает false при ошибке сети, API или сохранения.</summary>
    public async Task<bool> PollAsync(PollingWorkItem workItem, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workItem);

        var exchange = workItem.Exchange;
        var target = workItem.Target;
        var requestedAt = _timeProvider.GetUtcNow();
        var sideCode = ((int)target.Side).ToString(CultureInfo.InvariantCulture);

        try
        {
            var result = await workItem.Collector
                .CollectAsync(exchange, target, cancellationToken)
                .ConfigureAwait(false);
            var orders = new List<P2POrder>(result.Orders.Count);
            foreach (var order in result.Orders)
            {
                var paymentMethods = await _paymentMethodNormalizer
                    .NormalizeAsync(exchange.Name, order.PaymentMethodIds, cancellationToken)
                    .ConfigureAwait(false);
                orders.Add(order with { PaymentMethodIds = paymentMethods });
            }

            var completedAt = _timeProvider.GetUtcNow();

            var snapshot = new OrderBookSnapshot
            {
                Exchange = exchange.Name,
                TokenId = target.TokenId,
                CurrencyId = target.CurrencyId,
                Side = target.Side,
                CollectedAt = completedAt,
                Orders = orders,
            };

            var savedPath = await _sink.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
            var bestPrice = snapshot.BestPrice?.ToString(PriceFormat, CultureInfo.InvariantCulture) ?? "n/a";

            _logger.LogInformation(
                "Poll {RequestedAtUtc} {Exchange} {TokenId}/{CurrencyId} side={Side}: " +
                "HTTP {StatusCode}, orders={OrderCount}, bestPrice={BestPrice}, saved={SavedPath}",
                FormatUtc(requestedAt),
                exchange.Name,
                target.TokenId,
                target.CurrencyId,
                sideCode,
                result.HttpStatusCode,
                snapshot.OrderCount,
                bestPrice,
                savedPath);

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Poll {RequestedAtUtc} {Exchange} {TokenId}/{CurrencyId} side={Side} failed: {Error}",
                FormatUtc(requestedAt),
                exchange.Name,
                target.TokenId,
                target.CurrencyId,
                sideCode,
                exception.Message);
            return false;
        }
    }

    private static string FormatUtc(DateTimeOffset value)
    {
        return value.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);
    }
}

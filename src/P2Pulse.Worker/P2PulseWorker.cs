using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using P2Pulse.Worker.Scheduling;

namespace P2Pulse.Worker;

/// <summary>
/// Запускает независимую задачу опроса для каждой активной цели. Первый запрос
/// выполняется сразу, следующие — через интервал от начала предыдущего запроса
/// с случайным смещением ±1–3 секунды. Остаток интервала выдерживается PeriodicTimer.
/// </summary>
public sealed class P2PulseWorker(
    P2PulsePoller poller,
    IPollingJitter jitter,
    TimeProvider timeProvider,
    ILogger<P2PulseWorker> logger) : BackgroundService
{
    private const int MinJitterSeconds = 1;
    private const int MaxJitterSeconds = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var workItems = poller.GetWorkItems();
        logger.LogInformation(
            "P2Pulse worker started: {TargetCount} active target(s). First poll runs immediately; " +
            "later polls use PeriodicTimer with a random jitter of +/-{MinJitterSeconds}..{MaxJitterSeconds} seconds.",
            workItems.Count,
            MinJitterSeconds,
            MaxJitterSeconds);

        var targetLoops = workItems.Select(workItem => RunTargetLoopAsync(workItem, stoppingToken));
        await Task.WhenAll(targetLoops).ConfigureAwait(false);

        logger.LogInformation("P2Pulse worker stopped.");
    }

    private async Task RunTargetLoopAsync(PollingWorkItem workItem, CancellationToken stoppingToken)
    {
        try
        {
            var baseInterval = TimeSpan.FromSeconds(workItem.Exchange.PollingIntervalSeconds);

            while (!stoppingToken.IsCancellationRequested)
            {
                var pollStartedAt = timeProvider.GetUtcNow();
                await poller.PollAsync(workItem, stoppingToken).ConfigureAwait(false);
                if (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                var interval = baseInterval + jitter.NextOffset();
                if (interval <= TimeSpan.Zero)
                {
                    // Конфигурация не пропустит такой интервал, но защищаемся и от плохой реализации jitter.
                    logger.LogWarning(
                        "Jitter produced a non-positive interval for {Exchange}; using the base interval {IntervalSeconds}s.",
                        workItem.Exchange.Name,
                        workItem.Exchange.PollingIntervalSeconds);
                    interval = baseInterval;
                }

                // Интервал считается от начала запроса, поэтому медленный ответ не сдвигает
                // расписание на свою длительность. Оставшееся время ждём через PeriodicTimer.
                var remaining = interval - (timeProvider.GetUtcNow() - pollStartedAt);
                if (remaining <= TimeSpan.Zero)
                {
                    logger.LogDebug(
                        "Poll {Exchange} {TokenId}/{CurrencyId} took at least {IntervalSeconds:N1}s; " +
                        "the next poll starts immediately.",
                        workItem.Exchange.Name,
                        workItem.Target.TokenId,
                        workItem.Target.CurrencyId,
                        interval.TotalSeconds);
                    continue;
                }

                using var timer = new PeriodicTimer(remaining, timeProvider);
                if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Штатная остановка по Ctrl+C / SIGTERM.
        }
    }
}

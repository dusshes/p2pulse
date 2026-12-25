using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace P2Pulse.Worker;

/// <summary>Выполняет один цикл опроса по всем активным целям и завершает хост.</summary>
public sealed class RunOnceHostedService(
    P2PulsePoller poller,
    IHostApplicationLifetime applicationLifetime,
    ILogger<RunOnceHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var failedPolls = await poller.PollAllOnceAsync(stoppingToken).ConfigureAwait(false);
            if (failedPolls > 0)
            {
                Environment.ExitCode = 1;
                logger.LogWarning("One-shot run completed with {FailedPolls} failed target(s).", failedPolls);
            }
            else
            {
                logger.LogInformation("One-shot run completed successfully.");
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            Environment.ExitCode = 1;
        }
        catch (Exception exception)
        {
            Environment.ExitCode = 1;
            logger.LogError(exception, "One-shot run failed unexpectedly.");
        }
        finally
        {
            applicationLifetime.StopApplication();
        }
    }
}

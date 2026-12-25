using Microsoft.Extensions.Options;
using P2Pulse.Core.Models;

namespace P2Pulse.Worker.Options;

/// <summary>
/// Проверяет конфигурацию до старта опроса: ссылки на биржи, допустимые интервалы,
/// размер страницы и совместимость Output.Mode с числом активных целей.
/// </summary>
public sealed class P2PulseOptionsValidator : IValidateOptions<P2PulseOptions>
{
    public const int MinPollingIntervalSeconds = 4;
    public const int MaxPollingIntervalSeconds = 86_400;
    public const int MaxPageSize = 300;

    public ValidateOptionsResult Validate(string? name, P2PulseOptions options)
    {
        if (options is null)
        {
            return ValidateOptionsResult.Fail("P2Pulse configuration is missing.");
        }

        var errors = new List<string>();
        var enabledExchangeNames = ValidateExchanges(options, errors);
        var activeTargetCount = ValidateTargets(options, errors, enabledExchangeNames);
        ValidateOutput(options, errors, activeTargetCount);

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }

    private static HashSet<string> ValidateExchanges(P2PulseOptions options, List<string> errors)
    {
        var allNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var enabledNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (options.Exchanges.Count == 0)
        {
            errors.Add("Exchanges must contain at least one exchange.");
            return enabledNames;
        }

        for (var index = 0; index < options.Exchanges.Count; index++)
        {
            var exchange = options.Exchanges[index];
            if (exchange is null)
            {
                errors.Add($"Exchanges[{index}] must not be null.");
                continue;
            }

            var label = $"Exchanges[{index}]";
            var exchangeName = (exchange.Name ?? string.Empty).Trim();

            if (exchangeName.Length == 0)
            {
                errors.Add($"{label}.Name is required.");
            }
            else if (!allNames.Add(exchangeName))
            {
                errors.Add($"{label}.Name '{exchangeName}' is duplicated.");
            }

            if (!exchange.Enabled)
            {
                continue;
            }

            if (exchangeName.Length > 0)
            {
                enabledNames.Add(exchangeName);
            }

            var baseUrl = (exchange.BaseUrl ?? string.Empty).Trim();
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
                || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            {
                errors.Add($"{label}.BaseUrl must be an absolute HTTP(S) URL.");
            }

            if (string.IsNullOrWhiteSpace(exchange.Endpoint))
            {
                errors.Add($"{label}.Endpoint is required.");
            }

            if (exchange.PollingIntervalSeconds is < MinPollingIntervalSeconds or > MaxPollingIntervalSeconds)
            {
                errors.Add(
                    $"{label}.PollingIntervalSeconds must be between {MinPollingIntervalSeconds} " +
                    $"and {MaxPollingIntervalSeconds}.");
            }

            if (exchange.DefaultHeaders is null)
            {
                errors.Add($"{label}.DefaultHeaders must be an object.");
                continue;
            }

            foreach (var (headerName, headerValue) in exchange.DefaultHeaders)
            {
                if (string.IsNullOrWhiteSpace(headerName))
                {
                    errors.Add($"{label}.DefaultHeaders contains an empty header name.");
                }

                if (headerValue is null || headerValue.Contains('\r') || headerValue.Contains('\n'))
                {
                    errors.Add($"{label}.DefaultHeaders['{headerName}'] contains an invalid value.");
                }
            }
        }

        if (enabledNames.Count == 0)
        {
            errors.Add("At least one exchange must be enabled.");
        }

        return enabledNames;
    }

    private static int ValidateTargets(
        P2PulseOptions options,
        List<string> errors,
        HashSet<string> enabledExchangeNames)
    {
        if (options.Targets.Count == 0)
        {
            errors.Add("Targets must contain at least one target.");
        }

        var activeTargetCount = 0;
        for (var index = 0; index < options.Targets.Count; index++)
        {
            var target = options.Targets[index];
            if (target is null)
            {
                errors.Add($"Targets[{index}] must not be null.");
                continue;
            }

            var label = $"Targets[{index}]";
            var exchangeName = (target.Exchange ?? string.Empty).Trim();

            if (exchangeName.Length == 0)
            {
                errors.Add($"{label}.Exchange is required.");
            }
            else if (!enabledExchangeNames.Contains(exchangeName))
            {
                errors.Add($"{label}.Exchange '{exchangeName}' is not an enabled exchange.");
            }
            else
            {
                activeTargetCount++;
            }

            if (string.IsNullOrWhiteSpace(target.TokenId))
            {
                errors.Add($"{label}.TokenId is required.");
            }

            if (string.IsNullOrWhiteSpace(target.CurrencyId))
            {
                errors.Add($"{label}.CurrencyId is required.");
            }

            if (!Enum.IsDefined(target.Side))
            {
                errors.Add($"{label}.Side must be 0 (Buy) or 1 (Sell).");
            }

            if (target.PageSize is < 1 or > MaxPageSize)
            {
                errors.Add($"{label}.PageSize must be between 1 and {MaxPageSize}.");
            }
        }

        return activeTargetCount;
    }

    private static void ValidateOutput(P2PulseOptions options, List<string> errors, int activeTargetCount)
    {
        var output = options.Output;
        if (output is null)
        {
            errors.Add("Output section is required.");
            return;
        }

        if (string.IsNullOrWhiteSpace(output.Directory))
        {
            errors.Add("Output.Directory is required.");
        }

        if (!output.EnableJsonFile && !output.EnablePostgres)
        {
            errors.Add(
                "At least one of Output.EnableJsonFile and Output.EnablePostgres must be true.");
        }

        if (!Enum.IsDefined(output.Mode))
        {
            errors.Add("Output.Mode must be LatestOnly or Timestamped.");
            return;
        }

        if (output.Mode == OutputMode.LatestOnly)
        {
            if (activeTargetCount > 1)
            {
                errors.Add(
                    "Output.Mode=LatestOnly supports one active target. " +
                    "Use Timestamped to poll several targets without overwriting data.");
            }

            var fileName = (output.LatestFileName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(fileName)
                || fileName is "." or ".."
                || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
            {
                errors.Add("Output.LatestFileName must be a plain file name without directory components.");
            }
        }
    }
}

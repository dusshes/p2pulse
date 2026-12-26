using P2Pulse.Core.Models;

namespace P2Pulse.Collectors.Shared;

internal static class CollectorUri
{
    public static string Query(params (string Key, string Value)[] parameters)
    {
        return string.Join(
            "&",
            parameters.Select(static parameter =>
                $"{Uri.EscapeDataString(parameter.Key)}={Uri.EscapeDataString(parameter.Value)}"));
    }

    public static Uri Build(ExchangeConfig exchange, string query, string exchangeName)
    {
        if (string.IsNullOrWhiteSpace(exchange.BaseUrl) || string.IsNullOrWhiteSpace(exchange.Endpoint))
        {
            throw new ArgumentException(
                $"BaseUrl and Endpoint must not be empty for {exchangeName}.",
                nameof(exchange));
        }

        var combined = $"{exchange.BaseUrl.TrimEnd('/')}/{exchange.Endpoint.TrimStart('/')}";
        if (!Uri.TryCreate($"{combined}?{query}", UriKind.Absolute, out var requestUri)
            || (requestUri.Scheme != Uri.UriSchemeHttp && requestUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException(
                $"BaseUrl + Endpoint must form an absolute HTTP(S) URL for {exchangeName}; got '{combined}'.",
                nameof(exchange));
        }

        return requestUri;
    }
}

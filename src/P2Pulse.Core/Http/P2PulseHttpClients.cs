namespace P2Pulse.Core.Http;

/// <summary>Единое именование именованных клиентов IHttpClientFactory.</summary>
public static class P2PulseHttpClients
{
    public static string ForExchange(string exchangeName) => $"P2Pulse:{exchangeName}";
}

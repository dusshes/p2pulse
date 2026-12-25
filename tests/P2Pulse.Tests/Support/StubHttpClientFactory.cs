namespace P2Pulse.Tests.Support;

internal sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
{
    public string? RequestedClientName { get; private set; }

    public HttpClient CreateClient(string name)
    {
        RequestedClientName = name;
        return client;
    }
}

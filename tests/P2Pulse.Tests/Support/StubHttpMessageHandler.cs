using System.Net.Http.Headers;

namespace P2Pulse.Tests.Support;

internal sealed class StubHttpMessageHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
{
    public HttpMethod? Method { get; private set; }

    public Uri? RequestUri { get; private set; }

    public string? RequestBody { get; private set; }

    public Version? RequestVersion { get; private set; }

    public HttpVersionPolicy? VersionPolicy { get; private set; }

    public MediaTypeHeaderValue? ContentType { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Method = request.Method;
        RequestUri = request.RequestUri;
        RequestVersion = request.Version;
        VersionPolicy = request.VersionPolicy;
        ContentType = request.Content?.Headers.ContentType;
        RequestBody = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        return await responder(request, cancellationToken).ConfigureAwait(false);
    }
}

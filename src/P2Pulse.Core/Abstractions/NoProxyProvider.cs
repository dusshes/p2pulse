namespace P2Pulse.Core.Abstractions;

/// <summary>Заглушка MVP: всегда направляет запросы напрямую, без прокси.</summary>
public sealed class NoProxyProvider : IProxyProvider
{
    public ValueTask<Uri?> GetProxyAsync(string exchangeName, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult<Uri?>(null);
    }
}

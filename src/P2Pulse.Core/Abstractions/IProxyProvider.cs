namespace P2Pulse.Core.Abstractions;

/// <summary>
/// Точка расширения для будущего пула прокси. Возвращает URI прокси для площадки
/// или null, если запрос должен идти напрямую.
/// </summary>
public interface IProxyProvider
{
    ValueTask<Uri?> GetProxyAsync(string exchangeName, CancellationToken cancellationToken = default);
}

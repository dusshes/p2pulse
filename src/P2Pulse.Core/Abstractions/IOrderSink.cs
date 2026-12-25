using P2Pulse.Core.Models;

namespace P2Pulse.Core.Abstractions;

/// <summary>Приёмник нормализованных снимков стакана.</summary>
public interface IOrderSink
{
    /// <summary>Сохраняет снимок и возвращает адрес/путь, по которому его можно найти.</summary>
    Task<string> SaveAsync(OrderBookSnapshot snapshot, CancellationToken cancellationToken = default);
}

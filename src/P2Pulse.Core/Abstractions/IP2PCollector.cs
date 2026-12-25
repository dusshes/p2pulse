using P2Pulse.Core.Models;

namespace P2Pulse.Core.Abstractions;

/// <summary>
/// Контракт сборщика конкретной биржи. Новый коллектор регистрируется автоматически
/// и связывается с конфигурацией через <see cref="ExchangeName"/>.
/// </summary>
public interface IP2PCollector
{
    /// <summary>Имя биржи, совпадающее с ExchangeConfig.Name и PollingTarget.Exchange.</summary>
    string ExchangeName { get; }

    Task<P2PCollectionResult> CollectAsync(
        ExchangeConfig exchange,
        PollingTarget target,
        CancellationToken cancellationToken);
}

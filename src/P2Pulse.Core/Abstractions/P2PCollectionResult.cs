using P2Pulse.Core.Models;

namespace P2Pulse.Core.Abstractions;

/// <summary>Результат одного запроса стакана вместе с HTTP-статусом для наблюдаемости.</summary>
public sealed record P2PCollectionResult
{
    public required int HttpStatusCode { get; init; }

    public required IReadOnlyList<P2POrder> Orders { get; init; }
}

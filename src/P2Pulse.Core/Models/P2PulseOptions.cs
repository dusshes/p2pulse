namespace P2Pulse.Core.Models;

/// <summary>Корневая конфигурация приложения (секции Exchanges, Targets и Output).</summary>
public sealed class P2PulseOptions
{
    public List<ExchangeConfig> Exchanges { get; init; } = [];

    public List<PollingTarget> Targets { get; init; } = [];

    public OutputOptions Output { get; init; } = new();
}

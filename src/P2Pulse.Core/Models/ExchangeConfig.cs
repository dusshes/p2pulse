namespace P2Pulse.Core.Models;

/// <summary>
/// Настройки одной биржи. Имя <see cref="Name"/> связывает конфигурацию с коллектором.
/// </summary>
public sealed class ExchangeConfig
{
    public string Name { get; init; } = string.Empty;

    public bool Enabled { get; init; } = true;

    public string BaseUrl { get; init; } = string.Empty;

    public string Endpoint { get; init; } = string.Empty;

    public int PollingIntervalSeconds { get; init; } = 60;

    /// <summary>Заголовки, которые применяются к каждому HTTP-запросу этой площадки.</summary>
    public Dictionary<string, string> DefaultHeaders { get; init; } = [];
}

namespace P2Pulse.Worker.Scheduling;

/// <summary>
/// Случайное смещение от -3 до -1 или от +1 до +3 секунд.
/// Ноль не выбирается, поэтому запросы никогда не идут строго по одному интервалу.
/// </summary>
public sealed class RandomPollingJitter : IPollingJitter
{
    private const int MinMagnitudeSeconds = 1;
    private const int MaxMagnitudeSeconds = 3;

    public TimeSpan NextOffset()
    {
        var magnitude = Random.Shared.Next(MinMagnitudeSeconds, MaxMagnitudeSeconds + 1);
        var sign = Random.Shared.Next(2) == 0 ? -1 : 1;
        return TimeSpan.FromSeconds(sign * magnitude);
    }
}

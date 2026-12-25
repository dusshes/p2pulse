namespace P2Pulse.Worker.Scheduling;

/// <summary>Источник случайного смещения интервала опроса.</summary>
public interface IPollingJitter
{
    TimeSpan NextOffset();
}

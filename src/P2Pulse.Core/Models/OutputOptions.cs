namespace P2Pulse.Core.Models;

public enum OutputMode
{
    /// <summary>Атомарно перезаписывать один файл latest.json.</summary>
    LatestOnly = 0,

    /// <summary>Создавать новый файл bybit_{pair}_{timestamp}.json для каждого снимка.</summary>
    Timestamped = 1,
}

public sealed class OutputOptions
{
    /// <summary>Абсолютный путь или путь относительно рабочей директории процесса.</summary>
    public string Directory { get; init; } = "output";

    public OutputMode Mode { get; init; } = OutputMode.LatestOnly;

    /// <summary>Имя перезаписываемого файла в режиме <see cref="OutputMode.LatestOnly"/>.</summary>
    public string LatestFileName { get; init; } = "latest.json";
}

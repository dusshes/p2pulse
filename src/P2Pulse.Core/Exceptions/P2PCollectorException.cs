namespace P2Pulse.Core.Exceptions;

/// <summary>Ошибка получения или разбора ответа биржи.</summary>
public class P2PCollectorException : Exception
{
    public P2PCollectorException(string message, int? httpStatusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        HttpStatusCode = httpStatusCode;
    }

    public int? HttpStatusCode { get; }
}

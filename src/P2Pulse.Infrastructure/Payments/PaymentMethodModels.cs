namespace P2Pulse.Infrastructure.Payments;

/// <summary>Строка справочника способов оплаты, полученная от биржи.</summary>
public sealed record PaymentMethodDirectoryEntry(string RawCode, string? RawName);

/// <summary>Сохранённое сопоставление сырого кода способа оплаты с каноническим.</summary>
public sealed record PaymentMethodMapping(
    string Exchange,
    string RawCode,
    string? RawName,
    string CanonicalCode,
    bool IsMapped);

/// <summary>Итоги батчевого upsert справочника.</summary>
public sealed record PaymentMethodUpsertResult(int Processed, int Inserted, int Updated, int Mapped);

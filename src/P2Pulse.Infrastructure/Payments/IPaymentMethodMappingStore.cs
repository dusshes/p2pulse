namespace P2Pulse.Infrastructure.Payments;

/// <summary>
/// Хранилище payment_method_mappings и system_state. Вынесено за интерфейс,
/// чтобы нормализатор можно было тестировать без запущенного PostgreSQL.
/// </summary>
public interface IPaymentMethodMappingStore
{
    Task<IReadOnlyList<PaymentMethodMapping>> LoadAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Атомарно создаёт неизвестный код с временным canonical_code, если его ещё нет.
    /// Возвращает фактический canonical_code (важно при гонке с ручной разметкой).
    /// </summary>
    Task<string> InsertUnknownAsync(
        string exchange,
        string rawCode,
        string temporaryCanonicalCode,
        CancellationToken ct = default);

    Task<PaymentMethodUpsertResult> UpsertAsync(
        IReadOnlyList<PaymentMethodMapping> mappings,
        CancellationToken ct = default);

    Task<string?> GetSystemStateAsync(string key, CancellationToken ct = default);

    Task SetSystemStateAsync(string key, string value, CancellationToken ct = default);
}

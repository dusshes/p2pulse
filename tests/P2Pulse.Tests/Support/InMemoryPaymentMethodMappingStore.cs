using P2Pulse.Infrastructure.Payments;

namespace P2Pulse.Tests.Support;

/// <summary>Потокобезопасный in-memory двойник PostgreSQL-хранилища для unit-тестов.</summary>
public sealed class InMemoryPaymentMethodMappingStore : IPaymentMethodMappingStore
{
    private readonly object _gate = new();

    public List<PaymentMethodMapping> Mappings { get; } = [];

    public Dictionary<string, string> SystemState { get; } = new(StringComparer.Ordinal);

    public int LoadAllCalls { get; private set; }

    public int UpsertCalls { get; private set; }

    public List<(string Exchange, string RawCode, string TemporaryCanonicalCode)> InsertUnknownCalls { get; } = [];

    public Task<IReadOnlyList<PaymentMethodMapping>> LoadAllAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            LoadAllCalls++;
            return Task.FromResult<IReadOnlyList<PaymentMethodMapping>>(Mappings.ToArray());
        }
    }

    public Task<string> InsertUnknownAsync(
        string exchange,
        string rawCode,
        string temporaryCanonicalCode,
        CancellationToken ct = default)
    {
        lock (_gate)
        {
            InsertUnknownCalls.Add((exchange, rawCode, temporaryCanonicalCode));
            var existing = Mappings.FirstOrDefault(mapping =>
                string.Equals(mapping.Exchange, exchange, StringComparison.Ordinal)
                && string.Equals(mapping.RawCode, rawCode, StringComparison.Ordinal));
            if (existing is not null)
            {
                return Task.FromResult(existing.CanonicalCode);
            }

            Mappings.Add(new PaymentMethodMapping(exchange, rawCode, null, temporaryCanonicalCode, false));
            return Task.FromResult(temporaryCanonicalCode);
        }
    }

    public Task<PaymentMethodUpsertResult> UpsertAsync(
        IReadOnlyList<PaymentMethodMapping> mappings,
        CancellationToken ct = default)
    {
        lock (_gate)
        {
            UpsertCalls++;
            var inserted = 0;
            foreach (var mapping in mappings)
            {
                var index = Mappings.FindIndex(existing =>
                    string.Equals(existing.Exchange, mapping.Exchange, StringComparison.Ordinal)
                    && string.Equals(existing.RawCode, mapping.RawCode, StringComparison.Ordinal));
                if (index < 0)
                {
                    Mappings.Add(mapping);
                    inserted++;
                    continue;
                }

                var current = Mappings[index];
                // Повторяет условие нового SQL: строки is_mapped=false обновляются полностью,
                // подтверждённые вручную строки сохраняют свой canonical_code и is_mapped.
                var applyIncoming = !current.IsMapped;
                Mappings[index] = current with
                {
                    RawName = mapping.RawName,
                    CanonicalCode = applyIncoming ? mapping.CanonicalCode : current.CanonicalCode,
                    IsMapped = applyIncoming ? mapping.IsMapped : current.IsMapped,
                };
            }

            return Task.FromResult(new PaymentMethodUpsertResult(
                mappings.Count,
                inserted,
                mappings.Count - inserted,
                mappings.Count(static mapping => mapping.IsMapped)));
        }
    }

    public Task<string?> GetSystemStateAsync(string key, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(SystemState.GetValueOrDefault(key));
        }
    }

    public Task SetSystemStateAsync(string key, string value, CancellationToken ct = default)
    {
        lock (_gate)
        {
            SystemState[key] = value;
            return Task.CompletedTask;
        }
    }
}

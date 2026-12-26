using Microsoft.Extensions.Logging.Abstractions;
using P2Pulse.Infrastructure.Payments;
using P2Pulse.Tests.Support;

namespace P2Pulse.Tests;

public sealed class PostgresPaymentMethodNormalizerTests
{
    [Fact]
    public async Task NormalizeAsync_LoadsCache_ReturnsUppercaseDistinct_AndRefreshesAfter60Seconds()
    {
        var timeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
        var store = new InMemoryPaymentMethodMappingStore();
        store.Mappings.Add(new PaymentMethodMapping("OKX", "bank", null, "bank_transfer", true));
        var normalizer = CreateNormalizer(store, timeProvider);

        var first = await normalizer.NormalizeAsync("okx", ["bank", "BANK", "bank"]);

        Assert.Equal(new[] { "BANK_TRANSFER" }, first.ToArray());
        Assert.Equal(1, store.LoadAllCalls);
        Assert.Empty(store.InsertUnknownCalls);

        store.Mappings[0] = store.Mappings[0] with { CanonicalCode = "manual_bank" };
        timeProvider.Advance(TimeSpan.FromSeconds(30));
        var fromCache = await normalizer.NormalizeAsync("OKX", ["bank"]);

        Assert.Equal(new[] { "BANK_TRANSFER" }, fromCache.ToArray());
        Assert.Equal(1, store.LoadAllCalls);

        timeProvider.Advance(TimeSpan.FromSeconds(30));
        var afterRefresh = await normalizer.NormalizeAsync("OKX", ["bank"]);

        Assert.Equal(new[] { "MANUAL_BANK" }, afterRefresh.ToArray());
        Assert.Equal(2, store.LoadAllCalls);
    }

    [Fact]
    public async Task NormalizeAsync_AutoCreatesUnknownCodeOnce_AndDeduplicates()
    {
        var timeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
        var store = new InMemoryPaymentMethodMappingStore();
        var normalizer = CreateNormalizer(store, timeProvider);

        var first = await normalizer.NormalizeAsync("OKX", ["New-Code", "NEW-CODE", "new-code", " "]);

        Assert.Equal(new[] { "OKX_NEW-CODE" }, first.ToArray());
        var insert = Assert.Single(store.InsertUnknownCalls);
        Assert.Equal("OKX", insert.Exchange);
        Assert.Equal("New-Code", insert.RawCode);
        Assert.Equal("OKX_NEW-CODE", insert.TemporaryCanonicalCode);
        var mapping = Assert.Single(store.Mappings);
        Assert.Null(mapping.RawName);
        Assert.Equal("OKX_NEW-CODE", mapping.CanonicalCode);
        Assert.False(mapping.IsMapped);

        var second = await normalizer.NormalizeAsync("OKX", ["new-code"]);

        Assert.Equal(new[] { "OKX_NEW-CODE" }, second.ToArray());
        Assert.Single(store.InsertUnknownCalls);
        Assert.Single(store.Mappings);
    }

    [Fact]
    public async Task NormalizeAsync_WhenUnknownInsertFindsExistingMapping_ReturnsExistingCanonicalCode()
    {
        var timeProvider = new ManualTimeProvider(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
        var store = new InMemoryPaymentMethodMappingStore();
        var normalizer = CreateNormalizer(store, timeProvider);

        // Кеш уже загружен пустым, а в БД тем временем появилась ручная разметка.
        _ = await normalizer.NormalizeAsync("OKX", []);
        store.Mappings.Add(new PaymentMethodMapping("OKX", "bank", "Bank Transfer", "BANK_TRANSFER", true));

        var result = await normalizer.NormalizeAsync("OKX", ["bank"]);

        Assert.Equal(new[] { "BANK_TRANSFER" }, result.ToArray());
        Assert.Single(store.InsertUnknownCalls);
        Assert.True(Assert.Single(store.Mappings).IsMapped);
    }

    private static PostgresPaymentMethodNormalizer CreateNormalizer(
        InMemoryPaymentMethodMappingStore store,
        ManualTimeProvider timeProvider)
    {
        return new PostgresPaymentMethodNormalizer(
            store,
            timeProvider,
            NullLogger<PostgresPaymentMethodNormalizer>.Instance);
    }
}

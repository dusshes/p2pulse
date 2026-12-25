using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure.Output;

namespace P2Pulse.Tests;

public sealed class CompositeOrderSinkTests
{
    [Fact]
    public async Task SaveAsync_CallsEverySinkInOrder_AndJoinsLocations()
    {
        var calls = new List<string>();
        var composite = new CompositeOrderSink(
        [
            new RecordingSink("json", "file:///output/latest.json", calls),
            new RecordingSink("postgres", "postgres:active_orders[...]", calls),
        ]);
        var snapshot = new OrderBookSnapshot
        {
            Exchange = "Bybit",
            TokenId = "USDT",
            CurrencyId = "VND",
            Side = P2PSide.Buy,
            CollectedAt = new DateTimeOffset(2026, 12, 25, 13, 54, 38, TimeSpan.Zero),
            Orders = [],
        };

        var location = await composite.SaveAsync(snapshot, CancellationToken.None);

        Assert.Equal("json,postgres", string.Join(",", calls));
        Assert.Equal("file:///output/latest.json; postgres:active_orders[...]", location);
        Assert.Equal(2, composite.Count);
        Assert.Same(snapshot, RecordingSink.LastSnapshot);
    }

    private sealed class RecordingSink(
        string name,
        string location,
        List<string> calls) : IOrderSink
    {
        public static OrderBookSnapshot? LastSnapshot { get; private set; }

        public Task<string> SaveAsync(OrderBookSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            calls.Add(name);
            LastSnapshot = snapshot;
            return Task.FromResult(location);
        }
    }
}

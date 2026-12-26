using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using P2Pulse.Core.Abstractions;
using P2Pulse.Core.Models;
using P2Pulse.Worker;

namespace P2Pulse.Tests;

public sealed class P2PulsePollerTests
{
    [Fact]
    public async Task PollAsync_NormalizesPaymentMethods_BeforePassingSnapshotToSink()
    {
        var exchange = new ExchangeConfig
        {
            Name = "OKX",
            Enabled = true,
            BaseUrl = "https://okx.com",
            Endpoint = "/v3/c2c/tradingOrders/books",
            PollingIntervalSeconds = 30,
        };
        var target = new PollingTarget
        {
            Exchange = "OKX",
            TokenId = "USDT",
            CurrencyId = "VND",
            Side = P2PSide.Buy,
            PageSize = 20,
        };
        var sink = new CapturingSink();
        var normalizer = new StubNormalizer();
        var poller = new P2PulsePoller(
            Options.Create(new P2PulseOptions { Exchanges = [exchange], Targets = [target] }),
            [new StubCollector()],
            sink,
            normalizer,
            TimeProvider.System,
            NullLogger<P2PulsePoller>.Instance);

        var succeeded = await poller.PollAsync(
            Assert.Single(poller.GetWorkItems()),
            CancellationToken.None);

        Assert.True(succeeded);
        Assert.Equal("OKX", normalizer.LastExchange);
        Assert.Equal(new[] { "bank", "momo" }, normalizer.LastRawMethodIds);
        var snapshot = Assert.IsType<OrderBookSnapshot>(sink.Snapshot);
        Assert.Equal(
            new[] { "BANK_TRANSFER", "MOMO" },
            Assert.Single(snapshot.Orders).PaymentMethodIds);
        Assert.Equal("test:snapshot", sink.SavedPath);
    }

    private sealed class StubCollector : IP2PCollector
    {
        public string ExchangeName => "OKX";

        public Task<P2PCollectionResult> CollectAsync(
            ExchangeConfig exchange,
            PollingTarget target,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new P2PCollectionResult
            {
                HttpStatusCode = 200,
                Orders =
                [
                    new P2POrder
                    {
                        Id = "order-1",
                        MerchantId = "merchant-1",
                        MerchantName = "Merchant",
                        Price = 26000m,
                        AvailableQuantity = 100m,
                        MinAmount = 1000000m,
                        MaxAmount = 50000000m,
                        PaymentMethodIds = ["bank", "momo"],
                        TradeCount = 10,
                        CompletionRate = 99m,
                    },
                ],
            });
        }
    }

    private sealed class StubNormalizer : IPaymentMethodNormalizer
    {
        public string? LastExchange { get; private set; }

        public string[]? LastRawMethodIds { get; private set; }

        public ValueTask<IReadOnlyList<string>> NormalizeAsync(
            string exchange,
            IEnumerable<string> rawMethodIds,
            CancellationToken ct = default)
        {
            LastExchange = exchange;
            LastRawMethodIds = rawMethodIds.ToArray();
            IReadOnlyList<string> result = LastRawMethodIds
                .Select(static methodId => methodId switch
                {
                    "bank" => "BANK_TRANSFER",
                    _ => methodId.ToUpperInvariant(),
                })
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class CapturingSink : IOrderSink
    {
        public OrderBookSnapshot? Snapshot { get; private set; }

        public string SavedPath => "test:snapshot";

        public Task<string> SaveAsync(OrderBookSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            Snapshot = snapshot;
            return Task.FromResult(SavedPath);
        }
    }
}

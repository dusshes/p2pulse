using System.Text.Json;
using P2Pulse.Core.Models;
using P2Pulse.Infrastructure.Output;
using P2Pulse.Tests.Support;

namespace P2Pulse.Tests;

public sealed class JsonFileOrderSinkTests
{
    private static readonly DateTimeOffset SnapshotTime =
        new(2026, 12, 25, 10, 54, 36, 203, TimeSpan.Zero);

    [Fact]
    public async Task SaveAsync_LatestOnly_WritesJsonAndOverwritesPreviousSnapshot()
    {
        using var directory = new TemporaryDirectory();
        var sink = new JsonFileOrderSink(new OutputOptions
        {
            Directory = directory.Path,
            Mode = OutputMode.LatestOnly,
            LatestFileName = "latest.json",
        });

        var firstPath = await sink.SaveAsync(CreateSnapshot(), CancellationToken.None);

        Assert.Equal(Path.Combine(directory.Path, "latest.json"), firstPath);
        using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath)))
        {
            var root = document.RootElement;
            Assert.Equal("Bybit", root.GetProperty("exchange").GetString());
            Assert.Equal("USDT", root.GetProperty("tokenId").GetString());
            Assert.Equal("RUB", root.GetProperty("currencyId").GetString());
            Assert.Equal("0", root.GetProperty("side").GetString());
            Assert.Equal(83.10m, root.GetProperty("bestPrice").GetDecimal());
            Assert.Equal(2, root.GetProperty("orderCount").GetInt32());

            var orders = root.GetProperty("orders");
            Assert.Equal(2, orders.GetArrayLength());
            var firstOrder = orders[0];
            Assert.Equal("order-1", firstOrder.GetProperty("id").GetString());
            Assert.Equal("merchant-1", firstOrder.GetProperty("merchantId").GetString());
            Assert.Equal("Alice", firstOrder.GetProperty("merchantName").GetString());
            Assert.Equal(82.50m, firstOrder.GetProperty("price").GetDecimal());
            Assert.Equal(1000m, firstOrder.GetProperty("availableQuantity").GetDecimal());
            Assert.Equal(1000m, firstOrder.GetProperty("minAmount").GetDecimal());
            Assert.Equal(50000m, firstOrder.GetProperty("maxAmount").GetDecimal());
            Assert.Equal(
                new[] { "SBP" },
                firstOrder.GetProperty("paymentMethodIds").EnumerateArray().Select(x => x.GetString() ?? string.Empty).ToArray());
            Assert.Equal(12, firstOrder.GetProperty("tradeCount").GetInt32());
            Assert.Equal(98.5m, firstOrder.GetProperty("completionRate").GetDecimal());
            Assert.True(firstOrder.GetProperty("isVerified").GetBoolean());
            Assert.True(firstOrder.GetProperty("isOnline").GetBoolean());
            Assert.Equal(4.25m, firstOrder.GetProperty("avgReleaseTimeMinutes").GetDecimal());
            var secondOrder = orders[1];
            Assert.False(secondOrder.GetProperty("isVerified").GetBoolean());
            Assert.False(secondOrder.GetProperty("isOnline").GetBoolean());
            Assert.Equal(JsonValueKind.Null, secondOrder.GetProperty("avgReleaseTimeMinutes").ValueKind);
        }

        var secondPath = await sink.SaveAsync(
            CreateSnapshot() with { Side = P2PSide.Sell, Orders = [] },
            CancellationToken.None);

        Assert.Equal(firstPath, secondPath);
        Assert.Single(Directory.GetFiles(directory.Path));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
        using (var document = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath)))
        {
            var root = document.RootElement;
            Assert.Equal("1", root.GetProperty("side").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("bestPrice").ValueKind);
            Assert.Equal(0, root.GetProperty("orderCount").GetInt32());
            Assert.Equal(0, root.GetProperty("orders").GetArrayLength());
        }
    }

    [Fact]
    public async Task SaveAsync_Timestamped_UsesExchangePairAndUtcTimestamp_AndKeepsCollisions()
    {
        using var directory = new TemporaryDirectory();
        var sink = new JsonFileOrderSink(new OutputOptions
        {
            Directory = directory.Path,
            Mode = OutputMode.Timestamped,
        });
        var snapshot = CreateSnapshot() with { Side = P2PSide.Sell };

        var firstPath = await sink.SaveAsync(snapshot, CancellationToken.None);
        var secondPath = await sink.SaveAsync(
            snapshot with { Orders = [snapshot.Orders[1]] },
            CancellationToken.None);

        Assert.Equal("bybit_usdt_rub_20261225T105436203Z.json", Path.GetFileName(firstPath));
        Assert.Equal("bybit_usdt_rub_20261225T105436203Z_2.json", Path.GetFileName(secondPath));
        Assert.Equal(2, Directory.GetFiles(directory.Path, "*.json").Length);
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));

        using var firstDocument = JsonDocument.Parse(await File.ReadAllTextAsync(firstPath));
        Assert.Equal(82.50m, firstDocument.RootElement.GetProperty("bestPrice").GetDecimal());
        Assert.Equal(2, firstDocument.RootElement.GetProperty("orderCount").GetInt32());

        using var secondDocument = JsonDocument.Parse(await File.ReadAllTextAsync(secondPath));
        Assert.Equal(1, secondDocument.RootElement.GetProperty("orderCount").GetInt32());
    }

    [Fact]
    public async Task SaveAsync_Timestamped_ConcurrentSnapshotsWithSameTimestamp_DoNotOverwriteEachOther()
    {
        using var directory = new TemporaryDirectory();
        var sink = new JsonFileOrderSink(new OutputOptions
        {
            Directory = directory.Path,
            Mode = OutputMode.Timestamped,
        });
        var buySnapshot = CreateSnapshot();
        var sellSnapshot = CreateSnapshot() with
        {
            Side = P2PSide.Sell,
            Orders = [CreateSnapshot().Orders[0]],
        };

        var paths = await Task.WhenAll(
            sink.SaveAsync(buySnapshot, CancellationToken.None),
            sink.SaveAsync(sellSnapshot, CancellationToken.None));

        Assert.Equal(2, paths.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(2, Directory.GetFiles(directory.Path, "*.json").Length);
        var sides = new List<string>();
        foreach (var path in paths)
        {
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
            sides.Add(document.RootElement.GetProperty("side").GetString() ?? string.Empty);
        }

        Assert.Equal(new[] { "0", "1" }, sides.Order(StringComparer.Ordinal).ToArray());
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    [Fact]
    public async Task SaveAsync_LatestOnly_RejectsPathInFileName()
    {
        using var directory = new TemporaryDirectory();
        var sink = new JsonFileOrderSink(new OutputOptions
        {
            Directory = directory.Path,
            Mode = OutputMode.LatestOnly,
            LatestFileName = "../escape.json",
        });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sink.SaveAsync(CreateSnapshot(), CancellationToken.None));

        Assert.Contains("plain file name", exception.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    private static OrderBookSnapshot CreateSnapshot()
    {
        return new OrderBookSnapshot
        {
            Exchange = "Bybit",
            TokenId = "USDT",
            CurrencyId = "RUB",
            Side = P2PSide.Buy,
            CollectedAt = SnapshotTime,
            Orders =
            [
                new P2POrder
                {
                    Id = "order-1",
                    MerchantId = "merchant-1",
                    MerchantName = "Alice",
                    Price = 82.50m,
                    AvailableQuantity = 1000m,
                    MinAmount = 1000m,
                    MaxAmount = 50000m,
                    PaymentMethodIds = ["SBP"],
                    TradeCount = 12,
                    CompletionRate = 98.5m,
                    IsVerified = true,
                    IsOnline = true,
                    AvgReleaseTimeMinutes = 4.25m,
                },
                new P2POrder
                {
                    Id = "order-2",
                    MerchantId = "merchant-2",
                    MerchantName = "Bob",
                    Price = 83.10m,
                    AvailableQuantity = 500m,
                    MinAmount = 2000m,
                    MaxAmount = 40000m,
                    PaymentMethodIds = ["Tinkoff", "Sberbank"],
                    TradeCount = 7,
                    CompletionRate = 100m,
                },
            ],
        };
    }
}

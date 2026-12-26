using Microsoft.Extensions.Configuration;
using P2Pulse.Core.Models;
using P2Pulse.Worker.Options;

namespace P2Pulse.Tests;

public sealed class ConfigurationTests
{
    [Fact]
    public void DefaultAppSettings_BindsAllSections_AndPassesValidation()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"), optional: false)
            .Build();
        var options = Assert.IsType<P2PulseOptions>(configuration.Get<P2PulseOptions>());
        Assert.Equal(
            "Host=localhost;Port=5433;Database=p2pulse;Username=p2pulse;Password=p2pulse",
            configuration.GetConnectionString("Postgres"));

        string[] requiredHeaders =
        [
            "User-Agent",
            "Accept",
            "Accept-Language",
            "Origin",
            "Referer",
            "Sec-Ch-Ua",
            "Sec-Ch-Ua-Mobile",
            "Sec-Ch-Ua-Platform",
            "Sec-Fetch-Dest",
            "Sec-Fetch-Mode",
            "Sec-Fetch-Site",
        ];

        var expectedExchanges = new Dictionary<string, (string BaseUrl, string Endpoint, int Interval)>
        {
            ["Bybit"] = ("https://api2.bybit.com", "/fiat/otc/item/online", 30),
            ["OKX"] = ("https://okx.com", "/v3/c2c/tradingOrders/books", 30),
            ["HTX"] = ("https://htx.com", "/-/x/otc/v1/data/trade-market", 30),
            ["MEXC"] = ("https://www.mexc.com", "/api/platform/p2p/api/market", 30),
        };
        Assert.Equal(expectedExchanges.Count, options.Exchanges.Count);

        foreach (var (name, expected) in expectedExchanges)
        {
            var exchange = Assert.Single(options.Exchanges, item => item.Name == name);
            Assert.True(exchange.Enabled);
            Assert.Equal(expected.BaseUrl, exchange.BaseUrl);
            Assert.Equal(expected.Endpoint, exchange.Endpoint);
            Assert.Equal(expected.Interval, exchange.PollingIntervalSeconds);
            Assert.NotEmpty(exchange.DefaultHeaders);
            foreach (var headerName in requiredHeaders)
            {
                Assert.True(
                    exchange.DefaultHeaders.Keys.Any(key =>
                        string.Equals(key, headerName, StringComparison.OrdinalIgnoreCase)),
                    $"{name} is missing the '{headerName}' header.");
            }

            var targets = options.Targets
                .Where(target => target.Exchange == name)
                .OrderBy(target => (int)target.Side)
                .ToArray();
            Assert.Equal(2, targets.Length);
            Assert.Equal("USDT", targets[0].TokenId);
            Assert.Equal("VND", targets[0].CurrencyId);
            Assert.Equal(P2PSide.Buy, targets[0].Side);
            Assert.Equal("0", ((int)targets[0].Side).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(20, targets[0].PageSize);
            Assert.Equal("USDT", targets[1].TokenId);
            Assert.Equal("VND", targets[1].CurrencyId);
            Assert.Equal(P2PSide.Sell, targets[1].Side);
            Assert.Equal("1", ((int)targets[1].Side).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(20, targets[1].PageSize);
        }

        Assert.Equal(expectedExchanges.Count * 2, options.Targets.Count);
        var mexc = Assert.Single(options.Exchanges, item => item.Name == "MEXC");
        Assert.Equal("H5", mexc.DefaultHeaders["X-Client"]);
        Assert.Equal("h5", mexc.DefaultHeaders["x-platform-type"]);
        Assert.Equal("en-US", mexc.DefaultHeaders["language"]);

        Assert.Equal("output", options.Output.Directory);
        Assert.Equal(OutputMode.Timestamped, options.Output.Mode);
        Assert.Equal("latest.json", options.Output.LatestFileName);
        Assert.True(options.Output.EnableJsonFile);
        Assert.True(options.Output.EnablePostgres);

        var validation = new P2PulseOptionsValidator().Validate(null, options);
        Assert.True(validation.Succeeded, validation.FailureMessage);
    }

    [Fact]
    public void LatestOnly_WithTwoActiveTargets_FailsValidation()
    {
        var options = CreateValidOptions(OutputMode.LatestOnly);
        options.Targets.Add(new PollingTarget
        {
            Exchange = "Bybit",
            TokenId = "USDT",
            CurrencyId = "VND",
            Side = P2PSide.Sell,
            PageSize = 10,
        });

        var result = new P2PulseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("LatestOnly", result.FailureMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Timestamped_WithTwoActiveTargets_PassesValidation()
    {
        var options = CreateValidOptions(OutputMode.Timestamped);
        options.Targets.Add(new PollingTarget
        {
            Exchange = "Bybit",
            TokenId = "USDT",
            CurrencyId = "VND",
            Side = P2PSide.Sell,
            PageSize = 10,
        });

        var result = new P2PulseOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Fact]
    public void NoOutputSinks_FailsValidation()
    {
        var options = CreateValidOptions(
            OutputMode.Timestamped,
            enableJsonFile: false,
            enablePostgres: false);

        var result = new P2PulseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(
            "At least one of Output.EnableJsonFile and Output.EnablePostgres",
            result.FailureMessage ?? string.Empty,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TargetForDisabledExchange_AndTooShortInterval_FailValidation()
    {
        var options = CreateValidOptions(OutputMode.LatestOnly, pollingIntervalSeconds: 3);
        options.Exchanges[0] = new ExchangeConfig
        {
            Name = "Bybit",
            Enabled = false,
            BaseUrl = "https://api2.bybit.com",
            Endpoint = "/fiat/otc/item/online",
            PollingIntervalSeconds = 3,
        };

        var result = new P2PulseOptionsValidator().Validate(null, options);
        var message = result.FailureMessage ?? string.Empty;

        Assert.True(result.Failed);
        Assert.Contains("not an enabled exchange", message, StringComparison.Ordinal);
        Assert.Contains("At least one exchange must be enabled", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ShortPollingInterval_OnEnabledExchange_FailsValidation()
    {
        var options = CreateValidOptions(OutputMode.LatestOnly, pollingIntervalSeconds: 3);

        var result = new P2PulseOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("PollingIntervalSeconds", result.FailureMessage ?? string.Empty, StringComparison.Ordinal);
    }

    private static P2PulseOptions CreateValidOptions(
        OutputMode mode,
        int pollingIntervalSeconds = 30,
        bool enableJsonFile = true,
        bool enablePostgres = false)
    {
        return new P2PulseOptions
        {
            Exchanges =
            [
                new ExchangeConfig
                {
                    Name = "Bybit",
                    Enabled = true,
                    BaseUrl = "https://api2.bybit.com",
                    Endpoint = "/fiat/otc/item/online",
                    PollingIntervalSeconds = pollingIntervalSeconds,
                },
            ],
            Targets =
            [
                new PollingTarget
                {
                    Exchange = "Bybit",
                    TokenId = "USDT",
                    CurrencyId = "VND",
                    Side = P2PSide.Buy,
                    PageSize = 10,
                },
            ],
            Output = new OutputOptions
            {
                Directory = "output",
                Mode = mode,
                LatestFileName = "latest.json",
                EnableJsonFile = enableJsonFile,
                EnablePostgres = enablePostgres,
            },
        };
    }
}

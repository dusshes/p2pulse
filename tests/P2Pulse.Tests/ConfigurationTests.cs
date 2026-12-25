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

        var exchange = Assert.Single(options.Exchanges);
        Assert.Equal("Bybit", exchange.Name);
        Assert.True(exchange.Enabled);
        Assert.Equal("https://api2.bybit.com", exchange.BaseUrl);
        Assert.Equal("/fiat/otc/item/online", exchange.Endpoint);
        Assert.Equal(10, exchange.PollingIntervalSeconds);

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
        foreach (var headerName in requiredHeaders)
        {
            Assert.True(
                exchange.DefaultHeaders.Keys.Any(key => string.Equals(key, headerName, StringComparison.OrdinalIgnoreCase)),
                $"Default appsettings.json is missing the '{headerName}' header.");
        }

        Assert.Equal(2, options.Targets.Count);
        var buyTarget = options.Targets[0];
        Assert.Equal("Bybit", buyTarget.Exchange);
        Assert.Equal("USDT", buyTarget.TokenId);
        Assert.Equal("VND", buyTarget.CurrencyId);
        Assert.Equal(P2PSide.Buy, buyTarget.Side);
        Assert.Equal("0", ((int)buyTarget.Side).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(10, buyTarget.PageSize);

        var sellTarget = options.Targets[1];
        Assert.Equal("Bybit", sellTarget.Exchange);
        Assert.Equal("USDT", sellTarget.TokenId);
        Assert.Equal("VND", sellTarget.CurrencyId);
        Assert.Equal(P2PSide.Sell, sellTarget.Side);
        Assert.Equal("1", ((int)sellTarget.Side).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(10, sellTarget.PageSize);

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
        int pollingIntervalSeconds = 10,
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

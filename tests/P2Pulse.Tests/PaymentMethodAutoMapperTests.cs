using P2Pulse.Infrastructure.Payments;

namespace P2Pulse.Tests;

public sealed class PaymentMethodAutoMapperTests
{
    [Theory]
    [InlineData("Bank Transfer", "BANK_TRANSFER")]
    [InlineData("bank transfer (vietnam)", "BANK_TRANSFER")]
    [InlineData("Vietcombank", "VIETCOMBANK")]
    [InlineData("Techcom Bank", "TECHCOMBANK")]
    [InlineData("MB Bank", "MB_BANK")]
    [InlineData("ACB", "ACB")]
    [InlineData("BIDV", "BIDV")]
    [InlineData("VietinBank", "VIETINBANK")]
    [InlineData("MoMo", "MOMO")]
    [InlineData("Zalo Pay", "ZALOPAY")]
    [InlineData("Viettel Pay", "VIETTEL_PAY")]
    public void TryGetCanonicalCode_MatchesRulesCaseInsensitively(string rawName, string expected)
    {
        Assert.True(PaymentMethodAutoMapper.TryGetCanonicalCode(rawName, out var canonicalCode));
        Assert.Equal(expected, canonicalCode);
    }

    [Fact]
    public void FromDirectoryEntry_MapsKnownName_AndCreatesTemporaryCodeForUnknown()
    {
        var known = PaymentMethodAutoMapper.FromDirectoryEntry(
            "OKX",
            new PaymentMethodDirectoryEntry("bank", "Bank Transfer"));
        var unknown = PaymentMethodAutoMapper.FromDirectoryEntry(
            "OKX",
            new PaymentMethodDirectoryEntry(" new-method ", "  "));
        var namedUnknown = PaymentMethodAutoMapper.FromDirectoryEntry(
            "OKX",
            new PaymentMethodDirectoryEntry("shopee", "ShopeePay"));

        Assert.Equal("BANK_TRANSFER", known.CanonicalCode);
        Assert.True(known.IsMapped);
        Assert.Equal("new-method", unknown.RawCode);
        Assert.Null(unknown.RawName);
        Assert.Equal("OKX_NEW-METHOD", unknown.CanonicalCode);
        Assert.False(unknown.IsMapped);
        Assert.Equal("SHOPEEPAY", namedUnknown.CanonicalCode);
        Assert.False(namedUnknown.IsMapped);
    }
}

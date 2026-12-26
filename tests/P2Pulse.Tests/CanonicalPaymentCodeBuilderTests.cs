using P2Pulse.Infrastructure.Payments;

namespace P2Pulse.Tests;

public sealed class CanonicalPaymentCodeBuilderTests
{
    [Theory]
    [InlineData("Bank Transfer", "BANK_TRANSFER")]
    [InlineData("Banks transfer", "BANK_TRANSFER")]
    [InlineData("Bank Account", "BANK_TRANSFER")]
    [InlineData("Chuyển khoản ngân hàng", "BANK_TRANSFER")]
    [InlineData("Vietcombank", "VIETCOMBANK")]
    [InlineData("VCB", "VIETCOMBANK")]
    [InlineData("Techcombank", "TECHCOMBANK")]
    [InlineData("TCB", "TECHCOMBANK")]
    [InlineData("MB Bank", "MB_BANK")]
    [InlineData("MB – NH Quân đội", "MB_BANK")]
    [InlineData("MBBank", "MB_BANK")]
    [InlineData("VIB", "VIB")]
    [InlineData("ACB", "ACB")]
    [InlineData("BIDV", "BIDV")]
    [InlineData("Vietinbank", "VIETINBANK")]
    [InlineData("VietinBank", "VIETINBANK")]
    [InlineData("MoMo", "MOMO")]
    [InlineData("ZaloPay", "ZALOPAY")]
    [InlineData("ViettelPay", "VIETTEL_PAY")]
    [InlineData("Viettel Money", "VIETTEL_PAY")]
    public void Build_KnownSynonym_ReturnsMappedCanonicalTag(string rawName, string expected)
    {
        var result = CanonicalPaymentCodeBuilder.Build("OKX", "raw-code", rawName);

        Assert.Equal(expected, result.Code);
        Assert.True(result.IsMapped);
    }

    [Theory]
    [InlineData("ShopeePay", "SHOPEEPAY")]
    [InlineData("ShopeePay-SEA", "SHOPEEPAY_SEA")]
    [InlineData("VietQR (Napas)", "VIETQR_NAPAS")]
    [InlineData("  My__Bank -- (Test)  ", "MY_BANK_TEST")]
    [InlineData("A&B", "AB")]
    [InlineData("Ngân hàng (Thử nghiệm)", "NGÂN_HÀNG_THỬ_NGHIỆM")]
    public void Build_UnknownName_ReturnsUpperSnakeCaseUnmapped(string rawName, string expected)
    {
        var result = CanonicalPaymentCodeBuilder.Build("OKX", "raw-code", rawName);

        Assert.Equal(expected, result.Code);
        Assert.False(result.IsMapped);
    }

    [Fact]
    public void BuildFromName_RemovesParentheses_CollapsesSeparators_AndLimitsLength()
    {
        Assert.Equal(
            "BANKS_TRANSFER_VIETNAM",
            CanonicalPaymentCodeBuilder.BuildFromName("Banks transfer (Vietnam)"));

        var longCode = CanonicalPaymentCodeBuilder.BuildFromName(new string('a', 63) + " b");
        Assert.True(longCode.Length <= CanonicalPaymentCodeBuilder.MaxCodeLength);
        Assert.Equal(new string('A', 63), longCode);
        Assert.False(longCode.EndsWith('_'));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("***")]
    public void Build_WithoutUsableRawName_ReturnsTechnicalCodeUnmapped(string? rawName)
    {
        var result = CanonicalPaymentCodeBuilder.Build("bybit", "696", rawName);

        Assert.Equal("BYBIT_696", result.Code);
        Assert.False(result.IsMapped);
    }
}

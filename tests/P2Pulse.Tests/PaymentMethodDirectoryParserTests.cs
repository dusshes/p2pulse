using P2Pulse.Infrastructure.Payments;

namespace P2Pulse.Tests;

public sealed class PaymentMethodDirectoryParserTests
{
    [Fact]
    public void ParseBybit_ReadsPaymentConfigVo_AndSkipsBlankOrDuplicateCodes()
    {
        const string json = """
            {
              "ret_code": 0,
              "result": {
                "paymentConfigVo": [
                  { "paymentType": 6, "paymentName": "Bank Transfer" },
                  { "paymentType": "14", "paymentName": "Vietcombank" },
                  { "paymentType": 700, "paymentName": " " },
                  { "paymentType": "6", "paymentName": "Duplicate name" }
                ]
              }
            }
            """;

        var entries = PaymentMethodDirectoryParser.ParseBybit(json);

        Assert.Equal(
            new[]
            {
                new PaymentMethodDirectoryEntry("6", "Bank Transfer"),
                new PaymentMethodDirectoryEntry("14", "Vietcombank"),
                new PaymentMethodDirectoryEntry("700", null),
            },
            entries);
    }

    [Fact]
    public void ParseOkx_ReadsPaymentMethodAndDescription()
    {
        const string json = """
            {
              "code": 0,
              "data": [
                { "paymentMethod": "bank", "paymentMethodDescription": "Bank transfer" },
                {
                  "paymentMethod": "Techcom Bank",
                  "paymentMethodDescription": "Techcombank – NH Kỹ Thương VN"
                }
              ]
            }
            """;

        var entries = PaymentMethodDirectoryParser.ParseOkx(json);

        Assert.Equal(
            new[]
            {
                new PaymentMethodDirectoryEntry("bank", "Bank transfer"),
                new PaymentMethodDirectoryEntry("Techcom Bank", "Techcombank – NH Kỹ Thương VN"),
            },
            entries);
    }

    [Theory]
    [InlineData("payMethods")]
    [InlineData("payMethod")]
    public void ParseHtx_ReadsBothArrayAliases(string propertyName)
    {
        var json = $$"""
            {
              "code": 200,
              "success": true,
              "data": {
                "{{propertyName}}": [
                  { "payMethodId": 1, "name": "Bank Transfer" },
                  { "payMethodId": "106", "name": "Bank Transfer (Vietnam)" }
                ]
              }
            }
            """;

        var entries = PaymentMethodDirectoryParser.ParseHtx(json);

        Assert.Equal(
            new[]
            {
                new PaymentMethodDirectoryEntry("1", "Bank Transfer"),
                new PaymentMethodDirectoryEntry("106", "Bank Transfer (Vietnam)"),
            },
            entries);
    }

    [Fact]
    public void ParseMexc_ReadsIdAndName()
    {
        const string json = """
            {
              "code": 0,
              "msg": "success",
              "data": [
                { "id": 1, "name": "Bank Account", "nameCn": "银行卡" },
                { "id": "20", "name": "MoMo" },
                { "id": 37, "name": "Zalo Pay" }
              ]
            }
            """;

        var entries = PaymentMethodDirectoryParser.ParseMexc(json);

        Assert.Equal(
            new[]
            {
                new PaymentMethodDirectoryEntry("1", "Bank Account"),
                new PaymentMethodDirectoryEntry("20", "MoMo"),
                new PaymentMethodDirectoryEntry("37", "Zalo Pay"),
            },
            entries);
    }
}

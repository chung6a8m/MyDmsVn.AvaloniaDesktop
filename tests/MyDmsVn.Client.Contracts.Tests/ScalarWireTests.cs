using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Contracts.Tests.Harness;

namespace MyDmsVn.Client.Contracts.Tests;

public class ScalarWireTests
{
    [Fact]
    public void Int64Ids_Retain9007199254740993AndMaxValueAsStrings()
    {
        var sale = WireCodec.DecodeSales(FixtureCatalog.Read("docs/contracts/web2-v1/sales-update-request.json"));
        Assert.Equal(9007199254740993L, sale.Lines[0].SaleLineId);
        Assert.Equal(long.MaxValue, sale.Lines[2].SaleLineId);
        var json = JsonNode.Parse(WireCodec.EncodeSales(sale))!;
        Assert.Equal("9007199254740993", (string?)json["lines"]![0]!["saleLineId"]);
        Assert.Equal("9223372036854775807", (string?)json["lines"]![2]!["saleLineId"]);
    }

    [Fact]
    public void Int32IdsAndSecurityRevisions_RemainJsonNumbers()
    {
        using var sale = JsonDocument.Parse(WireCodec.EncodeSales(DocumentWireTests.Sale));
        Assert.Equal(JsonValueKind.Number, sale.RootElement.GetProperty("customerId").ValueKind);
        Assert.Equal(JsonValueKind.Number, sale.RootElement.GetProperty("lines")[0].GetProperty("productId").ValueKind);
        using var revision = JsonDocument.Parse(WireCodec.Encode(new RevisionWire(9007199254740993)));
        var field = revision.RootElement.GetProperty("expectedRevision");
        Assert.Equal(JsonValueKind.Number, field.ValueKind);
        Assert.Equal(9007199254740993L, field.GetInt64());
        Assert.Throws<JsonException>(() => WireCodec.Decode<RevisionWire>("""{"expectedRevision":"1"}"""u8.ToArray()));
    }

    [Theory]
    [InlineData("vi-VN")]
    [InlineData("en-US")]
    public void DateAndDecimalFields_UseInvariantStringsRegardlessOfCulture(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var sale = JsonNode.Parse(WireCodec.EncodeSales(DocumentWireTests.Sale))!;
            Assert.Equal("1.2500", (string?)sale["lines"]![0]!["qty"]);
            Assert.Equal("19.9000", (string?)sale["lines"]![0]!["unitPrice"]);
            Assert.Equal("2024-02-29", (string?)sale["saleDate"]);
            byte[] bytes = WireCodec.EncodeReceipt(DocumentWireTests.Receipt);
            var receipt = JsonNode.Parse(bytes)!;
            Assert.Equal("2024-02-29", (string?)receipt["receiptDate"]);
            Assert.Equal("2.5000", (string?)receipt["lines"]![0]!["quantity"]);
            Assert.Equal("19.9000", (string?)receipt["lines"]![0]!["unitCost"]);
            Assert.Equal(2.5000m, Assert.Single(WireCodec.DecodeReceipt(bytes).Lines).Quantity);
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Theory]
    [InlineData("AAAAAAAAAAF=")] // Nonzero padding bits decode to the same bytes as AAAAAAAAAAE=.
    [InlineData("AAAA")]
    [InlineData(" AAAAAAAAAAE=")]
    public void RowVersion_RejectsNonCanonicalOrNonEightByteBase64(string token)
    {
        var json = JsonNode.Parse(FixtureCatalog.Read("docs/contracts/web3-v1/receipt-update-request.json"))!;
        json["expectedVersion"] = token;
        Assert.Throws<JsonException>(() => WireCodec.DecodeReceipt(JsonSerializer.SerializeToUtf8Bytes(json)));
    }

    [Fact]
    public void AuditTimestamp_PreservesExactLexicalPrecision()
    {
        var ack = WireCodec.DecodeData<ReceiptPostedWire>(
            FixtureCatalog.Read("docs/contracts/web3-v1/receipt-post-response.json"));
        Assert.Equal("2026-11-01T02:03:04.1234567Z", ack.PostedAtUtc);
        var terminal = ack with { PostedAtUtc = "2026-11-01T02:03:04.1200000Z" };
        var encoded = WireCodec.Encode(terminal);
        Assert.Equal("2026-11-01T02:03:04.1200000Z", (string?)JsonNode.Parse(encoded)!["postedAtUtc"]);
        Assert.Equal(terminal, WireCodec.Decode<ReceiptPostedWire>(encoded));
        Assert.Throws<JsonException>(() => WireCodec.Encode(ack with { PostedAtUtc = "2026-11-01T00:00:00+07:00" }));
    }

    [Theory]
    [InlineData("receiptId", "0")]
    [InlineData("status", "Draft")]
    [InlineData("version", "AAAAAAAAAAE=")]
    [InlineData("postedAtUtc", "2026-11-01T02:03:04+07:00")]
    public void ReceiptPostAcknowledgement_RejectsInvalidFields(string field, string value)
    {
        var ack = JsonNode.Parse(FixtureCatalog.Read("docs/contracts/web3-v1/receipt-post-response.json"))!;
        ack["data"]![field] = value;
        Assert.Throws<JsonException>(() => WireCodec.DecodeData<ReceiptPostedWire>(JsonSerializer.SerializeToUtf8Bytes(ack)));
    }

    [Fact]
    public void SalesCreateRejectsPinnedNegativeMutations()
    {
        var fixture = FixtureCatalog.Read("docs/contracts/web2-v1/sales-create-request.json");
        var cases = JsonNode.Parse(FixtureCatalog.Read("docs/contracts/web2-v1/negative-cases.json"))!["cases"]!.AsArray()
            .Where(item => (string?)item!["fixture"] == "sales-create-request.json").ToArray();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var root = JsonNode.Parse(fixture)!;
            var keys = ((string)item!["pointer"]!).Split('/')[1..];
            var target = keys.Length == 1 ? root : root["lines"]![0]!;
            target[keys[^1]] = item["value"]!.DeepClone();
            Assert.Throws<JsonException>(() => WireCodec.DecodeSales(JsonSerializer.SerializeToUtf8Bytes(root)));
        }
    }
}

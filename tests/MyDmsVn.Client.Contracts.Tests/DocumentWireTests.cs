using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Contracts.Tests.Harness;

namespace MyDmsVn.Client.Contracts.Tests;

public class DocumentWireTests
{
    [Fact]
    public void SuccessEnvelope_RejectsNullData()
    {
        var envelope = """{"data":null}"""u8.ToArray();
        Assert.Throws<JsonException>(() => WireCodec.DecodeData<ReceiptPostedWire>(envelope));
        Assert.Throws<JsonException>(() => WireCodec.DecodeData<SalesPage>(envelope));
        Assert.Throws<JsonException>(() => WireCodec.DecodeData<OffsetPage>(envelope));
    }

    internal static readonly SalesDocumentWire Sale = new(new(2024, 2, 29), 11, 12, 13, null,
        [new(0, 41, 1.2500m, 19.9000m, false), new(0, 41, 2.0000m, 0.0000m, true)]);
    internal static readonly ReceiptDocumentWire Receipt = new(new(2024, 2, 29), 12, 13, null,
        [new(41, 2.5000m, 19.9000m)]);

    [Fact]
    public void Sales_RetainsDuplicateProductsGiftAndOrder()
    {
        byte[] bytes = WireCodec.EncodeSales(Sale);
        var lines = JsonNode.Parse(bytes)!["lines"]!.AsArray();
        Assert.Equal("0", (string?)lines[0]!["saleLineId"]);
        Assert.Equal(41, (int)lines[0]!["productId"]!);
        Assert.Equal(41, (int)lines[1]!["productId"]!);
        Assert.False((bool)lines[0]!["isGift"]!);
        Assert.True((bool)lines[1]!["isGift"]!);
        Assert.Equal(Sale.Lines, WireCodec.DecodeSales(bytes).Lines);
    }

    [Fact]
    public void Receipt_DuplicateProductsAreRejected()
    {
        var duplicate = Receipt with { Lines = [Receipt.Lines[0], new(41, 1m, 1m)] };
        Assert.Throws<ArgumentException>(() => WireCodec.EncodeReceipt(duplicate));
    }

    [Fact]
    public void SalesAndReceipt_DoNotRenameEachOthersFields()
    {
        var sale = JsonNode.Parse(WireCodec.EncodeSales(Sale))!;
        var receipt = JsonNode.Parse(WireCodec.EncodeReceipt(Receipt))!;
        Assert.Equal(["isGift", "productId", "qty", "saleLineId", "unitPrice"],
            sale["lines"]![0]!.AsObject().Select(p => p.Key).Order());
        Assert.Equal(["productId", "quantity", "unitCost"],
            receipt["lines"]![0]!.AsObject().Select(p => p.Key).Order());
        Assert.False(sale.AsObject().ContainsKey("note"));
        var frozen = WireCodec.DecodeReceipt(FixtureCatalog.Read("docs/contracts/web3-v1/receipt-update-request.json"));
        Assert.Equal([new(8, 3.0000m, 0m), new ReceiptLineWire(7, 1.5000m, 12.3456m)], frozen.Lines);
        Assert.Equal("AAAAAAAAAAE=", frozen.ExpectedVersion);
    }

    [Fact]
    public void FieldErrors_MapToSubmittedLineIdentityAfterUiReorder()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        var displayed = new List<Guid> { first, second };
        var sent = SubmittedLineMap.Capture(displayed);
        displayed.Reverse();
        var error = JsonNode.Parse(FixtureCatalog.Read("docs/contracts/web2-v1/error-400.json"))!["error"]!;
        var detail = error["details"]![0]!;
        var field = (string)detail["field"]!;
        Assert.Equal("lines[1].qty", field);
        int submittedIndex = int.Parse(field.AsSpan(6, field.IndexOf(']') - 6));
        Assert.Equal(second, sent.Resolve(submittedIndex));
        Assert.NotEqual(displayed[submittedIndex], sent.Resolve(submittedIndex));
        Assert.Throws<ArgumentOutOfRangeException>(() => sent.Resolve(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => sent.Resolve(2));
    }

    [Theory]
    [InlineData("receipt-list-empty-response.json", 0L)]
    [InlineData("balances-zero-response.json", 1L)]
    public void PagingModelsRejectTheOtherFamily(string fixture, long count)
    {
        var offset = FixtureCatalog.Read("docs/contracts/web3-v1/" + fixture);
        var page = WireCodec.DecodeData<OffsetPage>(offset);
        Assert.Equal((1, 25, count), (page.PageNumber, page.PageSize, page.TotalCount));
        Assert.Throws<JsonException>(() => WireCodec.DecodeData<SalesPage>(offset));
        var keyset = FixtureCatalog.Read("docs/contracts/web2-v1/sales-list-response.json");
        Assert.Single(WireCodec.DecodeData<SalesPage>(keyset).Items);
        Assert.Throws<JsonException>(() => WireCodec.DecodeData<OffsetPage>(keyset));

        var vectors = JsonNode.Parse(FixtureCatalog.Read("docs/contracts/web2-v1/opaque-cursor-vectors.json"))!;
        var data = JsonNode.Parse(keyset)!;
        data["data"]!["nextCursor"] = vectors["nextCursor"]!.DeepClone();
        Assert.Equal((string)vectors["nextCursor"]!, WireCodec.DecodeData<SalesPage>(JsonSerializer.SerializeToUtf8Bytes(data)).NextCursor);
    }
}

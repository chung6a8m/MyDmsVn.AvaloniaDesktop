using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Api.Operations;

// WEB4/WEB5 preserves the original command result. The read DTOs allow different
// defaults and are insufficient evidence for settling a mutation.
internal sealed record OriginalDocumentResult(long Id, SaleDetail? Sale = null, SalesPostReceipt? SalesPost = null,
    ReceiptDetail? Receipt = null, GoodsReceiptPostResult? ReceiptPost = null)
{
    internal static OriginalDocumentResult Read(string kind, JsonElement outcome)
    {
        if (outcome.ValueKind != JsonValueKind.Object || Encoding.UTF8.GetByteCount(outcome.GetRawText()) > 1_048_576)
            throw new JsonException("Invalid original command envelope.");

        var data = AuthCodec.Data(outcome);
        return kind switch
        {
            "Sales.Post" => PostedSale(data),
            "Receipt.Post" => PostedReceipt(data),
            "Sales.Create" or "Sales.Update" => ReadSale(data),
            "Receipt.Create" or "Receipt.Update" => ReadReceipt(data),
            _ => throw new JsonException("Unsupported original command result.")
        };
    }

    private static OriginalDocumentResult PostedSale(JsonElement data)
    {
        var posted = ReadFields.Object(data, fields =>
        {
            long id = fields.LongString("saleId");
            Require(fields.Text("status") == "Posted");
            return new SalesPostReceipt(id, PostedAt(fields), fields.Version("version"));
        });
        return new(posted.SaleId, SalesPost: posted);
    }

    private static OriginalDocumentResult PostedReceipt(JsonElement data)
    {
        var posted = ReadFields.Object(data, fields =>
        {
            long id = fields.LongString("receiptId");
            Require(fields.Text("status") == "Posted");
            return new GoodsReceiptPostResult(id, PostedAt(fields));
        });
        return new(posted.ReceiptId, ReceiptPost: posted);
    }

    private static DateTimeOffset PostedAt(ReadFields fields) =>
        DateTimeOffset.ParseExact(fields.Utc("postedAtUtc"), "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static OriginalDocumentResult ReadSale(JsonElement data)
    {
        var sale = ReadPayload.Sale(data);
        Require(sale.Status == DocumentStatus.Draft && ValidNumber(sale.SaleNumber, "SA"));
        ValidateSalesReference(sale.Customer);
        ValidateSalesReference(sale.Warehouse);
        ValidateSalesReference(sale.Employee);
        if (sale.Note is { } note)
            BoundedText(note, 1000);

        BigInteger total = 0;
        foreach (var line in sale.Lines)
        {
            ValidateSalesReference(new DocumentReference(line.ProductId, line.ProductDisplayName, line.ProductIsActive));
            Require(!string.IsNullOrWhiteSpace(line.Unit));
            BoundedText(line.Unit, 32);
            BigInteger quantity = Scaled(line.Quantity);
            BigInteger price = Scaled(line.UnitPrice);
            BigInteger expectedAmount = line.IsGift ? 0 : (quantity * price + 5000) / 10000;
            Require(expectedAmount == Scaled(line.LineAmount));
            total += expectedAmount;
        }
        Require(total == Scaled(sale.TotalAmount));
        return new(sale.SaleId, Sale: sale);
    }

    private static void ValidateSalesReference(DocumentReference reference)
    {
        Require(reference.IsActive && reference.DisplayName is not null);
        BoundedText(reference.DisplayName!, 291);
    }

    private static OriginalDocumentResult ReadReceipt(JsonElement data)
    {
        var receipt = ReadPayload.Receipt(data);
        Require(receipt.Status == DocumentStatus.Draft && receipt.ReceiptDate != default && ValidNumber(receipt.ReceiptNumber, "GR"));
        Require(receipt.Warehouse.IsActive && receipt.Warehouse.DisplayName is null);
        Require(receipt.Employee.IsActive && receipt.Employee.DisplayName is null);
        if (receipt.Note is { } note)
            BoundedText(note, 1000);

        foreach (var line in receipt.Lines)
            Require(line.ProductIsActive && line.ProductDisplayName is null);

        return new(receipt.ReceiptId, Receipt: receipt);
    }

    private static bool ValidNumber(string number, string prefix) =>
        number.Length == 12 && number.StartsWith(prefix, StringComparison.Ordinal)
        && number.AsSpan(2).IndexOfAnyExceptInRange('0', '9') == -1
        && number.AsSpan(2).IndexOfAnyExcept('0') >= 0;

    private static void BoundedText(string value, int max) => Require(value.Length <= max && !value.Contains('\0'));

    private static void Require(bool condition)
    {
        if (!condition)
            throw new JsonException("Invalid original document command result.");
    }

    private static BigInteger Scaled(decimal value) => new(value * 10_000m);
}

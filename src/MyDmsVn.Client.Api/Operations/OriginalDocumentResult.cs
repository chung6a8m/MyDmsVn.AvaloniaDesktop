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
internal static class OriginalDocumentResult
{
    private const decimal QuantityMax = 99999999999999.9999m;
    private const decimal PriceMax = 999999999999999.9999m;

    internal static (long Id, SaleDetail? Sale, SalesPostReceipt? SalesPost) Read(string kind, JsonElement outcome)
    {
        if (outcome.ValueKind != JsonValueKind.Object || Encoding.UTF8.GetByteCount(outcome.GetRawText()) > 1_048_576)
            throw new JsonException("Invalid original command envelope.");

        var data = AuthCodec.Data(outcome);
        return kind switch
        {
            "Sales.Post" => PostedSale(data),
            "Receipt.Post" => (PostedReceipt(data), null, null),
            "Sales.Create" or "Sales.Update" => Sale(data),
            "Receipt.Create" or "Receipt.Update" => (Receipt(data), null, null),
            _ => throw new JsonException("Unsupported original command result.")
        };
    }

    private static (long, SaleDetail?, SalesPostReceipt) PostedSale(JsonElement data)
    {
        var posted = ReadFields.Object(data, fields =>
        {
            long id = fields.LongString("saleId");
            Require(fields.Text("status") == "Posted");
            string timestamp = fields.Utc("postedAtUtc");
            var postedAt = DateTimeOffset.ParseExact(timestamp, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            return new SalesPostReceipt(id, postedAt, fields.Version("version"));
        });
        return (posted.SaleId, null, posted);
    }

    private static long PostedReceipt(JsonElement data) => ReadFields.Object(data, fields =>
    {
        long id = fields.LongString("receiptId");
        Require(fields.Text("status") == "Posted");
        _ = fields.Utc("postedAtUtc");
        return id;
    });

    private static (long Id, SaleDetail Sale, SalesPostReceipt?) Sale(JsonElement data)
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
        return (sale.SaleId, sale, null);
    }

    private static void ValidateSalesReference(DocumentReference reference)
    {
        Require(reference.IsActive && reference.DisplayName is not null);
        BoundedText(reference.DisplayName!, 291);
    }

    private static long Receipt(JsonElement data) => ReadFields.Object(data, fields =>
    {
        long id = Header(fields, "receipt", "GR");
        Reference(fields, "warehouse", displayName: false);
        Reference(fields, "employee", displayName: false);
        Require(fields.NullableUtc("postedAtUtc") is null);
        if (fields.NullableText("note") is { } note)
            BoundedText(note, 1000);

        var lines = ReadFields.Array(fields.Required("lines"), ReceiptLine);
        ValidateOrder(lines);
        Require(lines.Select(line => line.ProductId).Distinct().Count() == lines.Count);
        return id;
    });

    private static ResultLine ReceiptLine(JsonElement data) => ReadFields.Object(data, fields =>
    {
        var line = Line(fields, "receiptLineId", "lineNumber", displayName: false);
        _ = fields.Decimal("quantity", 4, QuantityMax, positive: true);
        _ = fields.Decimal("unitCost", 4, PriceMax);
        return line;
    });

    private static long Header(ReadFields fields, string prefix, string numberPrefix)
    {
        long id = fields.LongString(prefix + "Id");
        string number = fields.Text(prefix + "Number");
        Require(ValidNumber(number, numberPrefix));
        _ = fields.Date(prefix + "Date");
        Require(fields.Text("status") == "Draft");
        _ = fields.Version("version");
        return id;
    }

    private static bool ValidNumber(string number, string prefix) =>
        number.Length == 12 && number.StartsWith(prefix, StringComparison.Ordinal)
        && number.AsSpan(2).IndexOfAnyExceptInRange('0', '9') == -1
        && number.AsSpan(2).IndexOfAnyExcept('0') >= 0;

    private static void Reference(ReadFields fields, string prefix, bool displayName)
    {
        _ = fields.Int(prefix + "Id");
        ReferenceDisplay(fields, prefix, displayName);
    }

    private static void ReferenceDisplay(ReadFields fields, string prefix, bool displayName)
    {
        Require(fields.Boolean(prefix + "IsActive"));
        if (displayName)
            BoundedText(fields.Text(prefix + "DisplayName"), 291);
        else
            Require(fields.NullableText(prefix + "DisplayName") is null);
    }

    private static ResultLine Line(ReadFields fields, string identity, string number, bool displayName)
    {
        var line = new ResultLine(fields.LongString(identity), fields.Int(number), fields.Int("productId"));
        ReferenceDisplay(fields, "product", displayName);
        return line;
    }

    private static void ValidateOrder(IReadOnlyList<ResultLine> lines)
    {
        Require(lines.Count is >= 1 and <= 200);
        var ids = new HashSet<long>();
        for (int index = 0; index < lines.Count; index++)
            Require(lines[index].Number == index + 1 && ids.Add(lines[index].Id));
    }

    private static void BoundedText(string value, int max) => Require(value.Length <= max && !value.Contains('\0'));

    private static void Require(bool condition)
    {
        if (!condition)
            throw new JsonException("Invalid original document command result.");
    }

    private static BigInteger Scaled(decimal value) => new(value * 10_000m);

    private sealed record ResultLine(long Id, int Number, int ProductId, BigInteger Amount = default);
}

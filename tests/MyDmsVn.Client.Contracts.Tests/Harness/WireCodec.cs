using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal static class WireCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true
    };

    public static T Decode<T>(byte[] json) =>
        JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("Missing JSON value.");
    public static byte[] Encode<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);
    public static T DecodeData<T>(byte[] json) => Decode<Envelope<T>>(json).Data;

    public static SalesDocumentWire DecodeSales(byte[] json) => ValidateSale(Decode<SalesDocumentWire>(json));
    public static byte[] EncodeSales(SalesDocumentWire value) => Encode(ValidateSale(value));

    public static ReceiptDocumentWire DecodeReceipt(byte[] json)
    {
        var receipt = Decode<ReceiptDocumentWire>(json);
        try { ValidateReceipt(receipt); }
        catch (ArgumentException ex) { throw new JsonException(ex.Message, ex); }
        return receipt;
    }

    public static byte[] EncodeReceipt(ReceiptDocumentWire value)
    {
        ValidateReceipt(value);
        return Encode(value);
    }

    private static SalesDocumentWire ValidateSale(SalesDocumentWire sale)
    {
        ValidateHeader(sale.SaleDate, sale.EmployeeId, sale.WarehouseId, sale.Note, sale.Lines.Count);
        if (sale.CustomerId <= 0)
            throw new JsonException("Expected positive customerId.");
        var saved = new HashSet<long>();
        foreach (var line in sale.Lines)
        {
            if (line is null || line.ProductId <= 0)
                throw new JsonException("Expected line with positive productId.");
            if (line.SaleLineId != 0 && (sale.ExpectedVersion is null || !saved.Add(line.SaleLineId)))
                throw new JsonException("Only updated drafts may contain distinct saved line IDs.");
        }
        return sale;
    }

    private static void ValidateReceipt(ReceiptDocumentWire receipt)
    {
        ValidateHeader(receipt.ReceiptDate, receipt.EmployeeId, receipt.WarehouseId, receipt.Note, receipt.Lines.Count);
        var products = new HashSet<int>();
        foreach (var line in receipt.Lines)
        {
            if (line is null || line.ProductId <= 0 || !products.Add(line.ProductId))
                throw new ArgumentException("Receipt lines require distinct positive product IDs.");
        }
    }

    private static void ValidateHeader(DateOnly date, int employeeId, int warehouseId, string? note, int lineCount)
    {
        if (date == default || employeeId <= 0 || warehouseId <= 0 || lineCount is < 1 or > 200)
            throw new JsonException("Invalid document date, reference or line count.");
        if (note?.Length > 1000 || note?.Contains('\0') == true)
            throw new JsonException("Invalid document note.");
    }
}

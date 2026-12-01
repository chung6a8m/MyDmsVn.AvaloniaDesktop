using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

internal static class WireCodec
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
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
    public static T DecodeData<T>(byte[] json) =>
        Decode<Envelope<T>>(json).Data ?? throw new JsonException("Missing success payload.");

    public static SalesDocumentWire DecodeSales(byte[] json) => ValidateShape(Decode<SalesDocumentWire>(json));
    public static ReceiptDocumentWire DecodeReceipt(byte[] json) => ValidateShape(Decode<ReceiptDocumentWire>(json));

    // Fingerprinting accepts every wire-shaped request. Submission also checks line identity.
    public static byte[] EncodeSales(SalesDocumentWire value)
    {
        ValidateShape(value);
        var saved = new HashSet<long>();
        if (value.Lines.Any(line => line.SaleLineId != 0 && !saved.Add(line.SaleLineId)))
            throw new JsonException("Saved Sales line IDs must be distinct.");
        return Encode(value);
    }

    public static byte[] EncodeReceipt(ReceiptDocumentWire value)
    {
        ValidateShape(value);
        var products = new HashSet<int>();
        if (value.Lines.Any(line => !products.Add(line.ProductId)))
            throw new ArgumentException("Receipt lines require distinct product IDs.");
        return Encode(value);
    }

    internal static SalesDocumentWire ValidateShape(SalesDocumentWire sale)
    {
        ValidateHeader(sale.SaleDate, sale.EmployeeId, sale.WarehouseId, sale.Note, sale.Lines.Count);
        if (sale.CustomerId <= 0)
            throw new JsonException("Expected positive customerId.");
        foreach (var line in sale.Lines)
        {
            if (line is null || line.ProductId <= 0)
                throw new JsonException("Expected line with positive productId.");
            if (line.SaleLineId != 0 && sale.ExpectedVersion is null)
                throw new JsonException("Only updated drafts may contain saved line IDs.");
        }
        return sale;
    }

    internal static ReceiptDocumentWire ValidateShape(ReceiptDocumentWire receipt)
    {
        ValidateHeader(receipt.ReceiptDate, receipt.EmployeeId, receipt.WarehouseId, receipt.Note, receipt.Lines.Count);
        if (receipt.Lines.Any(line => line is null || line.ProductId <= 0))
            throw new JsonException("Expected line with positive productId.");
        return receipt;
    }

    private static void ValidateHeader(DateOnly date, int employeeId, int warehouseId, string? note, int lineCount)
    {
        if (date == default || employeeId <= 0 || warehouseId <= 0 || lineCount is < 1 or > 200)
            throw new JsonException("Invalid document date, reference or line count.");
        if (note?.Length > 1000 || note?.Contains('\0') == true)
            throw new JsonException("Invalid document note.");
        if (note is not null)
        {
            // JsonSerializer otherwise replaces unpaired UTF-16 surrogates, changing the fingerprint.
            try { StrictUtf8.GetByteCount(note); }
            catch (EncoderFallbackException ex) { throw new JsonException("Invalid Unicode in note.", ex); }
        }
    }
}

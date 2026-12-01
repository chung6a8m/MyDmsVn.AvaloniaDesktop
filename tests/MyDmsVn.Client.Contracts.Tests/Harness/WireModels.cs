using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyDmsVn.Client.Contracts.Tests.Harness;

// Save request probes. Only note and expectedVersion may be absent.
internal sealed record SalesDocumentWire(
    [property: JsonRequired] DateOnly SaleDate,
    [property: JsonRequired] int CustomerId,
    [property: JsonRequired] int WarehouseId,
    [property: JsonRequired] int EmployeeId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note,
    [property: JsonRequired] IReadOnlyList<SalesLineWire> Lines,
    [property: JsonConverter(typeof(RowVersion)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ExpectedVersion = null);

internal sealed record SalesLineWire(
    [property: JsonRequired, JsonConverter(typeof(Int64String))] long SaleLineId,
    [property: JsonRequired] int ProductId,
    [property: JsonRequired, JsonConverter(typeof(QuantityString))] decimal Qty,
    [property: JsonRequired, JsonConverter(typeof(PriceString))] decimal UnitPrice,
    [property: JsonRequired, JsonPropertyName("isGift")] bool Gift);

internal sealed record ReceiptDocumentWire(
    [property: JsonRequired] DateOnly ReceiptDate,
    [property: JsonRequired] int WarehouseId,
    [property: JsonRequired] int EmployeeId,
    string? Note,
    [property: JsonRequired] IReadOnlyList<ReceiptLineWire> Lines,
    [property: JsonConverter(typeof(RowVersion)), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ExpectedVersion = null);

internal sealed record ReceiptLineWire(
    [property: JsonRequired] int ProductId,
    [property: JsonRequired, JsonConverter(typeof(QuantityString))] decimal Quantity,
    [property: JsonRequired, JsonConverter(typeof(PriceString))] decimal UnitCost);

internal sealed record RevisionWire([property: JsonRequired] long ExpectedRevision);
internal sealed record ReceiptPostedWire
{
    [JsonConverter(typeof(Int64String))]
    public required long ReceiptId
    {
        get;
        init => field = value > 0 ? value : throw new JsonException("Expected a positive receiptId.");
    }

    public required string Status
    {
        get;
        init => field = value == "Posted" ? value : throw new JsonException("Expected a Posted acknowledgement.");
    }

    [JsonConverter(typeof(UtcToken))]
    public required string PostedAtUtc { get; init; }
}

internal sealed record Envelope<T>([property: JsonRequired] T Data);
// These probes consume the pagination envelope only. Feature tests own row schemas.
internal sealed record SalesPage([property: JsonRequired] JsonElement[] Items,
    string? NextCursor = null, string? PreviousCursor = null);
internal sealed record OffsetPage(
    [property: JsonRequired] JsonElement[] Items,
    [property: JsonRequired] int PageNumber,
    [property: JsonRequired] int PageSize,
    [property: JsonRequired, JsonConverter(typeof(Int64String))] long TotalCount);

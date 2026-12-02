using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Api.Sales;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Api.Tests;

public sealed class SalesDraftTransportTests
{
    [Theory]
    [InlineData("sales-create")]
    [InlineData("sales-update")]
    [InlineData("max-exact-decimal")]
    [InlineData("200-ordered-sales-lines")]
    [InlineData("equivalent-precision")]
    [InlineData("missing-note")]
    [InlineData("null-note")]
    [InlineData("empty-note")]
    [InlineData("unicode-escaping")]
    [InlineData("unicode-composed")]
    [InlineData("unicode-decomposed-distinct")]
    [InlineData("line-order-different")]
    [InlineData("gift-different")]
    [InlineData("version-different")]
    [InlineData("line-id-different")]
    public void Save_draft_uses_pinned_ordered_payload_and_fingerprint(string name)
    {
        using var fixture = Open("web4-v1", "fingerprint-vectors");
        var vector = fixture.RootElement.GetProperty("vectors").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name);
        var intent = vector.GetProperty("intent");
        var body = intent.GetProperty("body");
        var expected = JsonNode.Parse(vector.GetProperty("canonical").GetString()!)!["body"]!.AsObject();
        if (expected.TryGetPropertyValue("note", out var note) && note is null)
            expected.Remove("note");

        var sale = Submission(intent, body);
        var (request, fingerprint) = SalesWriteCodec.Encode(sale);
        using var wire = JsonDocument.Parse(request);

        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected), wire.RootElement));
        Assert.Equal(vector.GetProperty("sha256").GetString(), fingerprint);
    }

    [Fact]
    public void Existing_line_ids_and_original_rowversion_cannot_be_lost_or_replaced()
    {
        using var fixture = Open("web4-v1", "sales-update-intent");
        var intent = fixture.RootElement;
        var sale = Submission(intent, intent.GetProperty("body"));
        Assert.Throws<ArgumentException>(() => SalesWriteCodec.Encode(Copy(sale.Lines, sale.SaleId, null)));
        Assert.Throws<ArgumentException>(() => SalesWriteCodec.Encode(Copy(
            [sale.Lines[0], sale.Lines[1] with { SaleLineId = sale.Lines[0].SaleLineId }], sale.SaleId, sale.OriginalVersion)));
        Assert.Throws<ArgumentException>(() => SalesWriteCodec.Encode(Copy(sale.Lines, null, null)));
        Assert.Throws<ArgumentException>(() => SalesWriteCodec.Encode(Copy(
            [sale.Lines[0] with { Quantity = 0.00001m }], sale.SaleId, sale.OriginalVersion)));

        SalesSubmission Copy(IReadOnlyList<SalesSubmittedLine> lines, long? target, string? version) =>
            new(sale.SaleDate, sale.CustomerId, sale.WarehouseId, sale.EmployeeId, sale.Note, lines, target, version);
    }

    [Fact]
    public async Task Baseline_fetches_fresh_permissions_before_reading_the_exact_sale_row()
    {
        const string capability = "/api/v1/auth/capabilities?feature=sales";
        const string route = "/api/v1/sales-receipts/9223372036854775807";
        using var fixture = Open("web2-v1", "sales-get-draft-response");
        var requests = new ConcurrentQueue<SessionClientTests.ObservedRequest>();
        bool writeGranted = false;
        JsonNode detail = JsonNode.Parse(fixture.RootElement.GetRawText())!;
        using var handler = new SessionClientTests.Script((_, path) => Task.FromResult(path switch
        {
            capability => SessionClientTests.Ok(JsonSerializer.Serialize(new { read = true, write = writeGranted })),
            route => SessionClientTests.Json(detail.ToJsonString()),
            _ => SessionClientTests.Default(path)
        }), requests);
        using var client = new SessionClient(_ => handler);
        var token = TestContext.Current.CancellationToken;
        var session = await client.LoginAsync(ConnectionProfile.Create("Sales", "https://sales.example"), "alice", "test", token);
        ISalesWriteApi writes = client;
        requests.Clear();

        Assert.False((await writes.ReadSalesWriteBaselineAsync(session, long.MaxValue, token)).Authorized);
        Assert.Equal(capability, Assert.Single(requests).Path);
        requests.Clear();

        writeGranted = true;
        var granted = await writes.ReadSalesWriteBaselineAsync(session, long.MaxValue, token);
        Assert.True(granted.Authorized);
        Assert.Equal("AAAAAAAAAAI=", granted.Current?.Version);
        Assert.Equal(new[] { capability, route }, requests.Select(request => request.Path));

        detail["data"]!["saleId"] = "7";
        var error = await Assert.ThrowsAsync<ClientApiException>(() =>
            writes.ReadSalesWriteBaselineAsync(session, long.MaxValue, token));
        Assert.Equal(ApiFailure.InvalidResponse, error.Failure);
    }

    private static SalesSubmission Submission(JsonElement intent, JsonElement body)
    {
        var lines = body.GetProperty("lines").EnumerateArray().Select(line =>
            new SalesSubmittedLine(Guid.NewGuid(), Id(line.GetProperty("saleLineId")),
                line.GetProperty("productId").GetInt32(), Number(line, "qty"), Number(line, "unitPrice"),
                line.GetProperty("isGift").GetBoolean())).ToArray();
        return new SalesSubmission(
            saleDate: DateOnly.ParseExact(body.GetProperty("saleDate").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            customerId: body.GetProperty("customerId").GetInt32(),
            warehouseId: body.GetProperty("warehouseId").GetInt32(),
            employeeId: body.GetProperty("employeeId").GetInt32(),
            note: body.TryGetProperty("note", out var note) ? note.GetString() : null,
            saleId: Id(intent.GetProperty("requestTargetId")),
            originalVersion: body.TryGetProperty("expectedVersion", out var version) ? version.GetString() : null,
            lines: lines);
    }

    private static long? Id(JsonElement element)
    {
        string? value = element.GetString();
        return value is null or "0" ? null : long.Parse(value, CultureInfo.InvariantCulture);
    }

    private static decimal Number(JsonElement line, string member) =>
        decimal.Parse(line.GetProperty(member).GetString()!, CultureInfo.InvariantCulture);

    private static JsonDocument Open(string suite, string name) =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", suite, name + ".json")));
}

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MyDmsVn.Client.Contracts.Tests.Harness;
using Xunit;

namespace MyDmsVn.Client.Contracts.Tests;

public class ProtocolTests
{
    [Fact]
    public void CanonicalFingerprint_MatchesPinnedVectors()
    {
        using var vectors = JsonDocument.Parse(FixtureCatalog.Read("docs/contracts/web4-v1/fingerprint-vectors.json"));
        var items = vectors.RootElement.GetProperty("vectors");
        Assert.Equal(24, items.GetArrayLength());
        foreach (var item in items.EnumerateArray())
        {
            var intent = CanonicalIntent.Decode(item.GetProperty("intent"));
            Assert.Equal(item.GetProperty("canonical").GetString(), CanonicalIntent.Encode(intent));
            Assert.Equal(item.GetProperty("sha256").GetString(), CanonicalIntent.Hash(intent));
        }
    }

    [Theory]
    [InlineData("\"actorUserId\": 1")]
    [InlineData("\"rou\\u0074eScope\": \"/api/v1/sales-receipts\"")]
    public void Web4RejectsExtraOrDuplicateIntentMembers(string member)
    {
        var json = Encoding.UTF8.GetString(FixtureCatalog.Read("docs/contracts/web4-v1/sales-create-intent.json"));
        using var duplicate = JsonDocument.Parse(json.Insert(json.IndexOf('{') + 1, member + ","));
        Assert.Throws<JsonException>(() => CanonicalIntent.Decode(duplicate.RootElement));
    }

    [Theory]
    [InlineData("sales-update")]
    [InlineData("sales-post")]
    public void SalesVersionAliasesAreBoundedAt128Characters(string name)
    {
        var node = JsonNode.Parse(FixtureCatalog.Read($"docs/contracts/web4-v1/{name}-intent.json"))!;
        string version = (string)node["body"]!["expectedVersion"]!;
        var expected = CanonicalIntent.Hash(CanonicalIntent.Decode(JsonSerializer.SerializeToElement(node)));
        node["body"]!["expectedVersion"] = version.PadLeft(128);
        Assert.Equal(expected, CanonicalIntent.Hash(CanonicalIntent.Decode(JsonSerializer.SerializeToElement(node))));
        node["body"]!["expectedVersion"] = version.PadLeft(129);
        Assert.Throws<JsonException>(() => CanonicalIntent.Decode(JsonSerializer.SerializeToElement(node)));
    }

    [Theory]
    [InlineData("sales-update", "saleLineId", "ed88f9932622d9f267e5e05516dabbadded3290553627f0d73445d1cc2ecd2b4")]
    [InlineData("receipt-create", "productId", "fa235a2a9d03ae251f050015303f2bdf17ad156d53e9308c1c2133d130d99331")]
    public void Web4CanFingerprintLinesThatSubmissionRejects(string name, string field, string expected)
    {
        var node = JsonNode.Parse(FixtureCatalog.Read($"docs/contracts/web4-v1/{name}-intent.json"))!;
        var lines = node["body"]!["lines"]!;
        lines[1]![field] = lines[0]![field]!.DeepClone();
        var intent = CanonicalIntent.Decode(JsonSerializer.SerializeToElement(node));
        // Independent SHA256 of the sorted UTF-8 fixture with this single field changed.
        Assert.Equal(expected, CanonicalIntent.Hash(intent));
        if (intent.Payload is ReceiptPayload receipt)
            Assert.Throws<ArgumentException>(() => WireCodec.EncodeReceipt(receipt.Document));
        else
            Assert.Throws<JsonException>(() => WireCodec.EncodeSales(Assert.IsType<SalesPayload>(intent.Payload).Document));
    }

    [Fact]
    public void CanonicalFingerprint_RejectsUnpairedSurrogateBeforeJsonEncoding()
    {
        var doc = DocumentWireTests.Sale with { Note = new string((char)0xD800, 1) };
        var intent = new DocumentIntent("Sales.Create", "POST", "/api/v1/sales-receipts", null, new SalesPayload(doc));
        Assert.Throws<JsonException>(() => CanonicalIntent.Hash(intent));
    }

    [Fact]
    public void SalesOrderOrGiftChange_ChangesFingerprint()
    {
        var sale = new SalesDocumentWire(new DateOnly(2024, 2, 29), 1, 2, 3, null,
            [new(0, 4, 1m, 2m, false), new(0, 4, 5m, 2m, true)]);
        var initial = new DocumentIntent("Sales.Create", "POST", "/api/v1/sales-receipts", null, new SalesPayload(sale));
        var original = CanonicalIntent.Hash(initial);
        var reordered = sale with { Lines = sale.Lines.Reverse().ToArray() };
        var gift = sale with { Lines = [sale.Lines[0] with { Gift = true }, sale.Lines[1]] };
        Assert.NotEqual(original, CanonicalIntent.Hash(initial with { Payload = new SalesPayload(reordered) }));
        Assert.NotEqual(original, CanonicalIntent.Hash(initial with { Payload = new SalesPayload(gift) }));
        Assert.Throws<ArgumentException>(() => CanonicalIntent.Hash(initial with { Method = "PUT" }));
        Assert.Throws<ArgumentException>(() => CanonicalIntent.Hash(initial with { Kind = "Receipt.Create" }));
    }

    [Fact]
    public void CatalogFingerprint_MatchesPinnedSourceVectors()
    {
        const string kind = "Catalog.products.Update";
        // Exact inputs from MasterWriteFingerprintTests. Fixed digests calculated independently
        // from tagged little-endian fields and length-prefixed UTF-8, using Python hashlib.
        Assert.Equal("47e6bcd030478e05cc3e4667758a3652619d4d5120f1d55fd862bdb59b5c7bac",
            CanonicalIntent.HashCatalog(kind, 3, ["A", "B\nC", "kg"]));
        Assert.Equal("2af3575fddaa89eaf57c5e7cebfa4a1f16ba30dacab2e4672cf95bb5e7d8fd2f",
            CanonicalIntent.HashCatalog(kind, 4, ["A", "B\nC", "kg"]));
        Assert.Equal("b76477d3911b95cf4206b14fd6f503bc906b45ef16bc1398f19541c49cac825b",
            CanonicalIntent.HashCatalog(kind, 3, ["A\nB", "C", "kg"]));
        Assert.Equal("e6305f74fc8fa319def2c079d0b6bce2a8d0bc93e95e514da211dc0b632310ba",
            CanonicalIntent.HashCatalog(kind, 3, [null]));
        Assert.Equal("8286da720535e3b54c6724ca4210f2844e13ff3c1a386e92c741205319ef9300",
            CanonicalIntent.HashCatalog(kind, 3, [""]));
        Assert.Equal("8800366c740d0a7f1f34eee6f3e4de769231907d6970da3b5115b4118acd4b03",
            CanonicalIntent.HashCatalog(kind, 3, ["catalog-rowversion-v1", "AAAAAAAAAAE=", "A", "B\nC", "kg"]));
        Assert.Throws<ArgumentException>(() => CanonicalIntent.HashCatalog(kind, 3, [0m]));
    }

    [Fact]
    public void SecurityProof_IsIndependentOfIntent()
    {
        Assert.Throws<ArgumentException>(() => CanonicalIntent.HashCatalog("Security.User.SetPassword", 2, []));
        var proof = OperationIdentity.NewSecurityProof();
        Assert.Matches("^[0-9a-f]{64}$", proof);
        Assert.NotEqual(proof, OperationIdentity.NewSecurityProof());
    }

    [Fact]
    public void MasterScopes_MatchTwelveCatalogAndTwelveSecurityKinds()
    {
        var source = Encoding.UTF8.GetString(FixtureCatalog.Read("src/MyDmsVn.Contracts/SecurityWriteProtocol.cs"));
        var kinds = Regex.Matches(source, "\"(Security\\.(?:User|Role)\\.\\w+)\"")
            .Select(match => match.Groups[1].Value).Distinct().Order().ToArray();
        Assert.Equal(12, kinds.Length);
        foreach (var kind in kinds)
        {
            var path = kind.EndsWith(".Import", StringComparison.Ordinal) ? "/api/v1/security/import/apply" : "/api/v1/security/mutations";
            Assert.Equal(new OperationScope("POST", path, !kind.EndsWith(".Create", StringComparison.Ordinal)), OperationScopes.Master.GetValueOrDefault(kind));
        }
        var catalogSource = Encoding.UTF8.GetString(FixtureCatalog.Read("src/MyDmsVn.Contracts/MasterWriteProtocol.cs"));
        var families = Regex.Match(catalogSource, @"CatalogFamilies = \{ ([^}]+) \}").Groups[1].Value;
        var names = Regex.Matches(families, "\"(\\w+)\"").Select(match => match.Groups[1].Value).ToArray();
        Assert.Equal(4, names.Length);
        foreach (var family in names)
        {
            var route = $"/api/v1/catalog/{family}";
            Assert.Equal(new OperationScope("POST", route, false), OperationScopes.Master[$"Catalog.{family}.Create"]);
            Assert.Equal(new OperationScope("PUT", route + "/{id}", true), OperationScopes.Master[$"Catalog.{family}.Update"]);
            Assert.Equal(new OperationScope("PUT", route + "/{id}/active", true), OperationScopes.Master[$"Catalog.{family}.SetActive"]);
        }
        Assert.Equal(24, OperationScopes.Master.Count);
    }
}

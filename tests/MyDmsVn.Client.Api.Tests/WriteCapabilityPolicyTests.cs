using System.Text.Json;
using MyDmsVn.Client.Api.Capabilities;
using MyDmsVn.Client.Api.Serialization;
using MyDmsVn.Client.Core.Capabilities;
using Xunit;

namespace MyDmsVn.Client.Api.Tests;

public class WriteCapabilityPolicyTests
{
    private static readonly Guid Epoch = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private static readonly IReadOnlyDictionary<string, SessionCapabilities> Granted =
        new Dictionary<string, SessionCapabilities>
        {
            ["sales"] = new(false, true, true),
            ["goods-receipts"] = new(false, true, true)
        };

    private static OperationCapabilityContext Document => DecodeDocument();
    private static OperationCapabilityContext Master =>
        DecodeMaster("""["Catalog.products.Create","Catalog.products.Update","Catalog.products.SetActive","Security.Role.Create"]""",
            "catalog-rowversion-v1");

    [Theory]
    [InlineData("Sales.Create")]
    [InlineData("Sales.Update")]
    [InlineData("Sales.Post")]
    [InlineData("Receipt.Create")]
    [InlineData("Receipt.Update")]
    [InlineData("Receipt.Post")]
    public void DocumentProfileUsesSixFixedKinds(string kind)
    {
        Assert.Equal(WriteCapabilityAssessment.Supported,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, kind, 42, Document, Granted, expectedEpoch: Epoch));
    }

    [Fact]
    public void DocumentPermissionsArePerFeatureAndIndependent()
    {
        var salesPostOnly = new Dictionary<string, SessionCapabilities> { ["sales"] = new(false, false, true) };
        Assert.Equal(WriteCapabilityAssessment.MissingPermission,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Receipt.Post", 42, Document, salesPostOnly));
        Assert.Equal(WriteCapabilityAssessment.MissingPermission,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Update", 42, Document, salesPostOnly));
        Assert.Equal(WriteCapabilityAssessment.Supported,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Post", 42, Document, salesPostOnly));
    }

    [Fact]
    public void MissingContextWrongActorAndChangedEpochFailClosed()
    {
        Assert.Equal(WriteCapabilityAssessment.UnverifiedContext,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Post", 42, null, Granted));
        Assert.Equal(WriteCapabilityAssessment.UnverifiedContext,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Post", 41, Document, Granted));
        Assert.Equal(WriteCapabilityAssessment.UnverifiedContext,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Post", 42, Document, Granted, expectedEpoch: Guid.NewGuid()));
    }

    [Fact]
    public void WrongProtocolAndUnknownKindDoNotDowngrade()
    {
        Assert.Equal(WriteCapabilityAssessment.UnsupportedProtocol,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Catalog.products.Create", 42, Document, Granted, true));
        Assert.Equal(WriteCapabilityAssessment.UnsupportedKind,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.DocumentWeb5, "Sales.Delete", 42, Document, Granted));
        Assert.Equal(WriteCapabilityAssessment.ReadOnly,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.ReadOnly, "Sales.Create", 42, Document, Granted));
    }

    [Theory]
    [InlineData("Catalog.products.Update")]
    [InlineData("Catalog.products.SetActive")]
    public void CatalogChangesRequireTheAdvertisedConcurrencyMode(string kind)
    {
        foreach (var mode in new[] { null, "other" })
        {
            var context = DecodeMaster(JsonSerializer.Serialize(new[] { kind }), mode);
            Assert.Equal(WriteCapabilityAssessment.MissingCatalogConcurrency,
                WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, kind, 42, context, Granted, true));
        }
        Assert.Equal(WriteCapabilityAssessment.Supported,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, kind, 42, Master, Granted, true));
    }

    [Fact]
    public void MasterRequiresExactAdvertisedClientKindAndSeparateWritePermission()
    {
        var master = DecodeMaster("""["Catalog.products.Create","Security.Role.Preview","Catalog.Products.Create"]""", null);
        Assert.Equal(WriteCapabilityAssessment.MissingPermission,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Catalog.products.Create", 42, master, Granted));
        Assert.Equal(WriteCapabilityAssessment.Supported,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Catalog.products.Create", 42, master, Granted, true));
        Assert.Equal(WriteCapabilityAssessment.UnsupportedKind,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Catalog.Products.Create", 42, master, Granted, true));
        Assert.Equal(WriteCapabilityAssessment.UnsupportedKind,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Security.Role.Preview", 42, master, Granted, true));
        Assert.Equal(WriteCapabilityAssessment.UnsupportedKind,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Security.Role.Create", 42, master, Granted, true));
        Assert.Equal(WriteCapabilityAssessment.Supported,
            WriteCapabilityPolicy.Evaluate(WriteCapabilityProfile.MasterWriteV1, "Security.Role.Create", 42, Master, Granted, true));
    }

    [Theory]
    [InlineData("""["Catalog.products.Update","Catalog.products.Update"]""")]
    [InlineData("""[42]""")]
    [InlineData("""null""")]
    public void MasterContextRejectsMalformedKinds(string kinds)
    {
        Assert.Throws<JsonException>(() => DecodeMaster(kinds, null));
    }

    private static OperationCapabilityContext DecodeDocument()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "web5-resolution-v1", "context-response.json")));
        return OperationContextCodec.Document(AuthCodec.Data(fixture.RootElement));
    }

    // Synthetic response shape sourced from MasterWriteContextResponse at the backend pin.
    private static OperationCapabilityContext DecodeMaster(string kinds, string? concurrency)
    {
        using var json = JsonDocument.Parse($$"""
            {"contractVersion":"master-write-v1","deploymentEpoch":"{{Epoch:D}}","actorUserId":42,
             "supportedKinds":{{kinds}},"certifiedNotExecuted":true,"catalogConcurrency":{{JsonSerializer.Serialize(concurrency)}}}
            """);
        return OperationContextCodec.Master(json.RootElement);
    }
}

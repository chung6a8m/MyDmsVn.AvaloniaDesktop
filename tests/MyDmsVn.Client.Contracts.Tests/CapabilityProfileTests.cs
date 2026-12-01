using MyDmsVn.Client.Contracts.Tests.Harness;
using Xunit;

namespace MyDmsVn.Client.Contracts.Tests;

public class CapabilityProfileTests
{
    private static readonly Guid Epoch = Guid.Parse("11111111-2222-4333-8444-555555555555");
    private static readonly CapabilitySnapshot Web5 = new("web5-resolution-v1", Epoch, 42, true, true, null, null, Epoch, 42);
    private static CapabilitySnapshot Master(params string[] kinds) =>
        Web5 with { Protocol = "master-write-v1", SupportedKinds = kinds.ToHashSet(StringComparer.Ordinal) };

    [Fact]
    public void MissingCapability_DeniesWriteWithoutDowngrade()
    {
        AssertDenied("write", Web5 with { CanWrite = false }, LocalProfile.DocumentWeb5, "Sales.Create");
        AssertDenied("post", Web5 with { CanPost = false }, LocalProfile.DocumentWeb5, "Receipt.Post");
        AssertDenied("protocol", Web5 with { Protocol = "web4-v1" }, LocalProfile.DocumentWeb5, "Sales.Update");
        AssertDenied("context", Web5 with { ActorUserId = 41 }, LocalProfile.DocumentWeb5, "Sales.Create");
        AssertDenied("context", Web5 with { DeploymentEpoch = Guid.NewGuid() }, LocalProfile.DocumentWeb5, "Sales.Create");
        AssertDenied("context", Web5 with { DeploymentEpoch = Guid.Empty, SessionEpoch = Guid.Empty }, LocalProfile.DocumentWeb5, "Sales.Create");
        AssertDenied("context", Web5 with { ActorUserId = 0, SessionActor = 0 }, LocalProfile.DocumentWeb5, "Sales.Create");
    }

    [Theory]
    [InlineData("Catalog.products.Update")]
    [InlineData("Catalog.warehouses.SetActive")]
    public void CatalogUpdate_RequiresCatalogRowversionV1(string kind)
    {
        var snapshot = Master(kind);
        AssertDenied("concurrency", snapshot, LocalProfile.MasterWriteV1, kind);
        AssertDenied("concurrency", snapshot with { CatalogConcurrency = "unknown" }, LocalProfile.MasterWriteV1, kind);
        Assert.True(CapabilityPolicy.Evaluate(snapshot with { CatalogConcurrency = "catalog-rowversion-v1" }, LocalProfile.MasterWriteV1, kind).Allowed);
        Assert.True(CapabilityPolicy.Evaluate(Master("Catalog.products.Create"), LocalProfile.MasterWriteV1, "Catalog.products.Create").Allowed);
    }

    [Fact]
    public void UnsupportedKind_DeniesEvenWhenProtocolMatches()
    {
        AssertDenied("kind", Master("Security.User.Update"), LocalProfile.MasterWriteV1, "Security.User.Create");
        AssertDenied("kind", Master("Security.Role.Preview"), LocalProfile.MasterWriteV1, "Security.Role.Preview");
        AssertDenied("kind", Master() with { SupportedKinds = null }, LocalProfile.MasterWriteV1, "Security.User.Create");
        AssertDenied("kind", Web5, LocalProfile.DocumentWeb5, "Catalog.products.Create");
    }

    [Fact]
    public void ReadOnlyProfile_NeverAdmitsWrite() =>
        AssertDenied("read-only", Web5, LocalProfile.ReadOnly, "Sales.Create");

    [Fact]
    public void DocumentWeb5_AdmitsSixFixedKindsWithoutSupportedKinds()
    {
        foreach (var family in new[] { "Sales", "Receipt" })
        foreach (var action in new[] { "Create", "Update", "Post" })
            Assert.True(CapabilityPolicy.Evaluate(Web5, LocalProfile.DocumentWeb5, $"{family}.{action}").Allowed);
        Assert.True(CapabilityPolicy.Evaluate(Web5 with { CanWrite = false }, LocalProfile.DocumentWeb5, "Sales.Post").Allowed);
    }

    [Fact]
    public void Web6Eligibility_NeverAdmitsBusinessWrite()
    {
        using var fixture = System.Text.Json.JsonDocument.Parse(FixtureCatalog.Read("docs/contracts/web6-resend-eligibility-v1/eligibility-allow.json"));
        var data = fixture.RootElement.GetProperty("data");
        Assert.Equal("ALLOW", data.GetProperty("decision").GetString());
        var snapshot = Web5 with { Protocol = data.GetProperty("contractVersion").GetString()! };
        foreach (var profile in Enum.GetValues<LocalProfile>())
            Assert.False(CapabilityPolicy.Evaluate(snapshot, profile, data.GetProperty("operationKind").GetString()!).Allowed);
    }

    private static void AssertDenied(string reason, CapabilitySnapshot snapshot, LocalProfile profile, string kind)
    {
        var admission = CapabilityPolicy.Evaluate(snapshot, profile, kind);
        Assert.False(admission.Allowed);
        Assert.Equal(reason, admission.Reason);
    }
}

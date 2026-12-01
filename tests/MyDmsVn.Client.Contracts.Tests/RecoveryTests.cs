using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Contracts.Tests.Harness;
using Xunit;

namespace MyDmsVn.Client.Contracts.Tests;

public class RecoveryTests
{
    private static ResolutionReply Fixture(string name)
    {
        using var doc = JsonDocument.Parse(FixtureCatalog.Read($"docs/contracts/web5-resolution-v1/{name}.json"));
        var data = doc.RootElement.GetProperty("data");
        string Str(string key) => data.GetProperty(key).GetString()!;
        var target = data.GetProperty("requestTargetId").GetString();
        var identity = new OperationIdentity(Str("contractVersion"), data.GetProperty("deploymentEpoch").GetGuid(),
            data.GetProperty("actorUserId").GetInt32(), data.GetProperty("operationId").GetGuid(), Str("requestFingerprint"),
            Str("operationKind"), Str("method"), Str("routeScope"), target is null ? null : long.Parse(target, CultureInfo.InvariantCulture));
        var terminal = data.GetProperty("terminal");
        var certificate = terminal.ValueKind == JsonValueKind.Null ? null : new TerminalCertificate(
            terminal.GetProperty("decisionId").GetString()!, terminal.GetProperty("caseId").GetString()!, terminal.GetProperty("decidedAtUtc").GetString()!);
        var outcome = data.GetProperty("outcome");
        return new(200, identity, Str("state"), outcome.ValueKind == JsonValueKind.Null ? null : outcome.Clone(), certificate);
    }

    [Theory]
    [InlineData("sales-create")]
    [InlineData("sales-update")]
    [InlineData("sales-post")]
    [InlineData("receipt-create")]
    [InlineData("receipt-update")]
    [InlineData("receipt-post")]
    public void OnlyExactCommittedDocumentOrCertificateIsTerminal(string stem)
    {
        var commit = Fixture(stem + "-committed");
        var pending = commit.Identity;
        Assert.Equal(RecoveryDisposition.Committed, RecoveryProbe.Classify(pending, commit));
        Assert.Equal(RecoveryDisposition.CertifiedNotExecuted, RecoveryProbe.Classify(pending, Fixture(stem + "-not-executed")));
        foreach (var state in new[] { "indeterminate", "result-expired", "result-unavailable" })
            Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(pending, Fixture($"{stem}-{state}")));
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(pending, commit with { Outcome = null }));
    }

    [Fact]
    public void IdentityMismatch_AlwaysKeepsPending()
    {
        var commit = Fixture("sales-update-committed");
        var pending = commit.Identity;
        var cert = Fixture("sales-update-not-executed");
        OperationIdentity[] mutations = [
            pending with { ActorUserId = 88 }, pending with { DeploymentEpoch = Guid.NewGuid() },
            pending with { Protocol = "master-write-v1" }, pending with { OperationId = Guid.NewGuid() },
            pending with { Fingerprint = new string('a', 64) }, pending with { Kind = "Receipt.Update" },
            pending with { Method = "POST" }, pending with { RouteScope = "/api/v1/sales-receipts" },
            pending with { TargetId = 7 }
        ];
        foreach (var other in mutations)
        {
            Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(other, commit));
            Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(other, cert));
        }
        var wrongId = JsonSerializer.SerializeToElement(new { data = new { saleId = "7", status = "Draft" } });
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(pending, commit with { Outcome = wrongId }));
    }

    [Theory]
    [InlineData("sales-post", "postedAtUtc", null)]
    [InlineData("sales-post", "version", null)]
    [InlineData("sales-post", "version", "\"AA==\"")]
    [InlineData("receipt-post", "postedAtUtc", "\"2024-02-30T00:00:00Z\"")]
    [InlineData("receipt-post", "version", "\"AAAAAAAAAAE=\"")]
    [InlineData("sales-create", "lines", null)]
    [InlineData("sales-update", "customerDisplayName", null)]
    [InlineData("sales-update", "totalAmount", "\"0.0000\"")]
    [InlineData("receipt-create", "employeeIsActive", "false")]
    [InlineData("receipt-update", "lines", "[]")]
    public void MalformedOriginalOutcomeKeepsPending(string stem, string field, string? replacement)
    {
        var reply = Fixture(stem + "-committed");
        var outcome = JsonObject.Create(reply.Outcome!.Value)!;
        var data = outcome["data"]!.AsObject();
        if (replacement == null) data.Remove(field);
        else data[field] = JsonNode.Parse(replacement);
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(reply.Identity,
            reply with { Outcome = JsonSerializer.SerializeToElement(outcome) }));
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(null)]
    public void Bare404409TimeoutAnd5xx_DoNotProveNotExecuted(int? status)
    {
        var cert = Fixture("sales-create-not-executed");
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(cert.Identity, cert with { HttpStatus = status }));
    }

    [Fact]
    public void CertifiedNotExecuted_IsNotAutomaticResend()
    {
        var cert = Fixture("sales-create-not-executed");
        Assert.Equal("2026-11-02T09:10:11.1234567Z", cert.Terminal!.DecidedAtUtc);
        Assert.Equal(RecoveryDisposition.CertifiedNotExecuted, RecoveryProbe.Classify(cert.Identity, cert));
        TerminalCertificate?[] invalid = [
            null, cert.Terminal with { CaseId = "" }, cert.Terminal with { DecisionId = Guid.Empty.ToString() },
            cert.Terminal with { DecidedAtUtc = "2026-02-30T09:10:11.1234567Z" }
        ];
        foreach (var terminal in invalid)
            Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(cert.Identity, cert with { Terminal = terminal }));
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(cert.Identity, cert with { Outcome = JsonSerializer.SerializeToElement(1) }));
    }

    [Fact]
    public void UpgradingProfile_DoesNotRelabelReadbackPending()
    {
        var reply = Fixture("receipt-update-committed");
        var pending = reply.Identity with { Protocol = "readback" };
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(pending, reply));
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(pending, reply with { Identity = pending }));
        Assert.Equal("readback", pending.Protocol);
    }

    [Fact]
    public void MasterResolution_MatchesResultIdSecurityOutcomeAndConflictCertificate()
    {
        var cert = Fixture("sales-create-not-executed");
        var identity = cert.Identity with { Protocol = "master-write-v1", Kind = "Catalog.products.Update",
            Method = "PUT", RouteScope = "/api/v1/catalog/products/{id}", TargetId = 3 };
        var commit = new ResolutionReply(200, identity, "COMMITTED", null, null, MasterResultId: 3);
        Assert.Equal(RecoveryDisposition.Committed, RecoveryProbe.Classify(identity, commit));
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(identity, commit with { MasterResultId = 4 }));
        var conflict = cert with { Identity = identity, RejectionCode = "Catalog.ConcurrencyConflict" };
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(identity, conflict));
        conflict = conflict with { Terminal = cert.Terminal! with { CaseId = $"rv-conflict-{identity.OperationId:D}" } };
        Assert.Equal(RecoveryDisposition.CertifiedNotExecuted, RecoveryProbe.Classify(identity, conflict));

        var security = identity with { Kind = "Security.User.Import", Method = "POST", RouteScope = "/api/v1/security/import/apply" };
        var import = commit with { Identity = security, Security = JsonSerializer.SerializeToElement(new { revision = 8, changed = true, addedCount = 1 }) };
        Assert.Equal(RecoveryDisposition.Committed, RecoveryProbe.Classify(security, import));
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(security, import with { Security = null }));
        Assert.Equal(RecoveryDisposition.KeepPending, RecoveryProbe.Classify(security, import with {
            Security = JsonSerializer.SerializeToElement(new { revision = "8", changed = true, addedCount = 1 }) }));
    }
}

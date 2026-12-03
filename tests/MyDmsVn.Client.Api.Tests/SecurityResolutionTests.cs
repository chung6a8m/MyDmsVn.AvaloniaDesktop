using System.Text.Json;
using System.Text.Json.Nodes;
using MyDmsVn.Client.Api.Operations;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Api.Tests;

public sealed class SecurityResolutionTests
{
    private const long Revision = 9007199254740993;

    [Theory]
    [InlineData("Security.User.SetPassword", null, null)]
    [InlineData("Security.User.SetMembership", Revision + 1, null)]
    [InlineData("Security.Role.Import", null, 2)]
    public void CommittedSecurityResultPreservesExactNumericRevision(string kind, long? related, int? added)
    {
        var pending = Pending(kind);
        var data = Result(pending, JsonValue.Create(Revision), related, added);
        var evidence = OperationEvidenceCodec.Read(JsonSerializer.SerializeToElement(data), pending);
        Assert.Equal(OperationOutcomeState.Committed, evidence?.State);
        Assert.Equal(Revision, evidence?.Security?.Revision);
        Assert.Equal(related, evidence?.Security?.RelatedRevision);
        Assert.Equal(added, evidence?.Security?.AddedCount);
    }

    [Theory]
    [InlineData("Security.User.SetPassword", Revision, null)]
    [InlineData("Security.User.SetMembership", null, null)]
    [InlineData("Security.Role.Import", null, null)]
    [InlineData("Security.Role.Update", null, 2)]
    public void OutcomeWithResultFieldsFromADifferentKindIsNotTerminal(string kind, long? related, int? added)
    {
        var pending = Pending(kind);
        var data = Result(pending, JsonValue.Create(Revision), related, added);
        Assert.Equal(OperationOutcomeState.Unknown, OperationEvidenceCodec.Read(JsonSerializer.SerializeToElement(data), pending)?.State);
    }

    [Fact]
    public void StringRevisionIsInvalidAndWrongProofCannotSettle()
    {
        var pending = Pending("Security.User.SetPassword");
        var data = Result(pending, JsonValue.Create("9007199254740993"), null, null);
        Assert.Throws<JsonException>(() => OperationEvidenceCodec.Read(JsonSerializer.SerializeToElement(data), pending));

        data["security"]!["revision"] = JsonNode.Parse("-0");
        Assert.Throws<JsonException>(() => OperationEvidenceCodec.Read(JsonSerializer.SerializeToElement(data), pending));

        data["security"]!["revision"] = JsonValue.Create(Revision);
        data["requestFingerprint"] = new string('a', 64);
        Assert.Null(OperationEvidenceCodec.Read(JsonSerializer.SerializeToElement(data), pending));
    }

    private static PendingOperation Pending(string kind) =>
        new("https://dev.example", "master-write-v1", Guid.NewGuid(), 5, Guid.NewGuid(), new string('b', 64),
            kind, "POST", kind.EndsWith(".Import", StringComparison.Ordinal)
                ? "/api/v1/security/import/apply" : "/api/v1/security/mutations", 6);

    private static JsonObject Result(PendingOperation pending, JsonNode revision, long? related, int? added) => new()
    {
        ["contractVersion"] = pending.Protocol,
        ["deploymentEpoch"] = pending.DeploymentEpoch.ToString("D"),
        ["actorUserId"] = pending.ActorUserId,
        ["operationId"] = pending.OperationId.ToString("D"),
        ["operationKind"] = pending.Kind,
        ["method"] = pending.Method,
        ["routeScope"] = pending.RouteScope,
        ["requestTargetId"] = pending.TargetId,
        ["requestFingerprint"] = pending.Fingerprint,
        ["state"] = "COMMITTED",
        ["resultId"] = pending.TargetId,
        ["security"] = new JsonObject
        {
            ["revision"] = revision,
            ["changed"] = true,
            ["relatedRevision"] = related,
            ["addedCount"] = added
        }
    };
}

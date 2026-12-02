using System.Collections.Frozen;
using System.Text.Json;
using MyDmsVn.Client.Core.Capabilities;
using static MyDmsVn.Client.Api.Serialization.StrictJson;

namespace MyDmsVn.Client.Api.Capabilities;

internal static class OperationContextCodec
{
    internal static OperationCapabilityContext LegacyDocument(JsonElement data)
    {
        Object(data, "contractVersion", "deploymentEpoch", "actorUserId");
        return Context(data, null, null);
    }

    internal static OperationCapabilityContext Document(JsonElement data)
    {
        Object(data, "contractVersion", "deploymentEpoch", "actorUserId", "sameKeyResendEnabled");
        _ = Boolean(data, "sameKeyResendEnabled");
        return Context(data, null, null);
    }

    internal static OperationCapabilityContext Master(JsonElement data)
    {
        // The selected Master response is defined by MasterWriteRequest.cs at the backend pin.
        Object(data, "contractVersion", "deploymentEpoch", "actorUserId",
            "supportedKinds", "certifiedNotExecuted", "catalogConcurrency");
        _ = Boolean(data, "certifiedNotExecuted");
        var supportedKinds = Required(data, "supportedKinds");
        if (supportedKinds.ValueKind != JsonValueKind.Array)
            throw new JsonException("Expected supported kinds array.");
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in supportedKinds.EnumerateArray())
        {
            var kind = String(item);
            if (string.IsNullOrWhiteSpace(kind) || !kinds.Add(kind))
                throw new JsonException("Invalid or duplicate operation kind.");
        }
        return Context(data, kinds.ToFrozenSet(StringComparer.Ordinal), OptionalString(data, "catalogConcurrency"));
    }

    private static OperationCapabilityContext Context(JsonElement data, IReadOnlySet<string>? kinds, string? concurrency)
    {
        var epochText = String(data, "deploymentEpoch");
        if (!Guid.TryParseExact(epochText, "D", out var epoch) || epoch == Guid.Empty || epochText != epoch.ToString("D"))
            throw new JsonException("Invalid deployment epoch.");
        return new OperationCapabilityContext(String(data, "contractVersion"), epoch, PositiveInt32(data, "actorUserId"),
            kinds, concurrency);
    }
}

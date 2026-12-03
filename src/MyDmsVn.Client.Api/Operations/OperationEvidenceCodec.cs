using System.Globalization;
using System.Text.Json;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Api.Operations;

internal static class OperationEvidenceCodec
{
    internal static OperationEvidence? Read(JsonElement data, PendingOperation pending)
    {
        bool master = pending.Protocol == "master-write-v1";
        bool legacy = pending.Protocol == "web4-v1";
        return ReadFields.Object(data, fields =>
        {
            // Read all members before classifying so mismatches and malformed payloads
            // cannot bypass strict shape validation.
            string protocol = legacy ? pending.Protocol : fields.Text("contractVersion");
            int actor = legacy ? pending.ActorUserId : fields.Int("actorUserId");
            string epoch = fields.Text("deploymentEpoch");
            string operation = fields.Text("operationId");
            string kind = fields.Text("operationKind");
            string method = fields.Text("method");
            string route = fields.Text("routeScope");
            long? target = master
                ? fields.OptionalNullableInt("requestTargetId")
                : DocumentTarget(fields.Required("requestTargetId"));
            string fingerprint = fields.Text("requestFingerprint");
            string state = fields.Text("state");
            var terminal = legacy ? default : master ? fields.Optional("terminal") : fields.Required("terminal");
            var outcome = master ? default : fields.Required("outcome");
            int? result = master ? fields.OptionalNullableInt("resultId") : null;
            var security = master ? fields.Optional("security") : default;
            string? rejectionCode = master ? fields.OptionalNullableText("rejectionCode") : null;

            if (protocol != pending.Protocol || actor != pending.ActorUserId
                || epoch != pending.DeploymentEpoch.ToString("D") || operation != pending.OperationId.ToString("D")
                || kind != pending.Kind || method != pending.Method || route != pending.RouteScope
                || target != pending.TargetId || fingerprint != pending.Fingerprint)
                return null;

            if (!legacy && state == "NOT_EXECUTED" && IsAbsent(outcome) && result is null && IsAbsent(security))
            {
                var certificate = Certificate(terminal, rejectionCode);
                if (rejectionCode is not null && (rejectionCode != "Catalog.ConcurrencyConflict" || !master
                    || !kind.StartsWith("Catalog.", StringComparison.Ordinal) || target is null
                    || certificate.CaseId != $"rv-conflict-{pending.OperationId:D}"))
                    return null;
                return new OperationEvidence(pending, OperationOutcomeState.CertifiedNotExecuted,
                    Certificate: certificate);
            }
            if (state != "COMMITTED" || !IsAbsent(terminal) || rejectionCode is not null)
                return new OperationEvidence(pending, OperationOutcomeState.Unknown);

            var document = master ? null : OriginalDocumentResult.Read(kind, outcome);
            long? resultId = master ? MasterResult(kind, result, security) : document?.Id;
            if (resultId is not > 0 || (target.HasValue && resultId != target))
                return new OperationEvidence(pending, OperationOutcomeState.Unknown);

            return new OperationEvidence(pending, OperationOutcomeState.Committed, resultId)
            {
                Sale = document?.Sale,
                SalesPost = document?.SalesPost,
                Receipt = document?.Receipt,
                ReceiptPost = document?.ReceiptPost
            };
        });
    }

    private static bool IsAbsent(JsonElement value) => value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null;

    private static long? DocumentTarget(JsonElement target)
    {
        if (target.ValueKind == JsonValueKind.Null)
            return null;
        string text = target.ValueKind == JsonValueKind.String ? target.GetString()! : "";
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long id)
            && id > 0 && text == id.ToString(CultureInfo.InvariantCulture)
            ? id : throw new JsonException("Invalid document operation target.");
    }

    private static RecoveryCertificate Certificate(JsonElement value, string? rejectionCode) =>
        ReadFields.Object(value, fields =>
        {
            string decision = fields.Text("decisionId");
            string caseId = fields.Text("caseId");
            string utc = fields.Text("decidedAtUtc");
            if (!Guid.TryParseExact(decision, "D", out var id) || decision != id.ToString("D")
                || id.Version != 4 || !"89ab".Contains(decision[19])
                || caseId.Length is < 1 or > 128
                || !caseId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
                || !DateTime.TryParseExact(utc, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                throw new JsonException("Invalid terminal certificate.");
            return new RecoveryCertificate(decision, caseId, utc, rejectionCode);
        });

    private static int? MasterResult(string kind, int? id, JsonElement security)
    {
        if (kind.StartsWith("Catalog.", StringComparison.Ordinal))
            return IsAbsent(security) ? id : null;

        return ReadFields.Object(security, fields =>
        {
            _ = fields.NumericCount("revision");
            _ = fields.Boolean("changed");
            _ = OptionalCount(fields.Optional("relatedRevision"));
            var addedCount = OptionalCount(fields.Optional("addedCount"));
            bool isImport = kind.EndsWith(".Import", StringComparison.Ordinal);
            return isImport == addedCount.HasValue && addedCount is not > int.MaxValue ? id : null;
        });
    }

    private static long? OptionalCount(JsonElement value) => IsAbsent(value) ? null
        : value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long count) && count >= 0
            ? count : throw new JsonException("Invalid Security revision or count.");
}

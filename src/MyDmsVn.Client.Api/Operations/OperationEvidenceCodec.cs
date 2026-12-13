using System.Globalization;
using System.Text.Json;
using MyDmsVn.Client.Api.Reads;
using MyDmsVn.Client.Api.Security;
using MyDmsVn.Client.Core.Features.Security;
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
                if (rejectionCode is not null && (!master || target is null || !MatchesRejection(pending, certificate)))
                    return null;
                return new OperationEvidence(pending, OperationOutcomeState.CertifiedNotExecuted,
                    Certificate: certificate);
            }
            if (state != "COMMITTED" || !IsAbsent(terminal) || rejectionCode is not null)
                return new OperationEvidence(pending, OperationOutcomeState.Unknown);

            var document = master ? null : OriginalDocumentResult.Read(kind, outcome);
            var securityResult = master && kind.StartsWith("Security.", StringComparison.Ordinal)
                ? SecurityResult(kind, security) : null;
            bool validMasterResult = securityResult is not null ||
                (kind.StartsWith("Catalog.", StringComparison.Ordinal) && IsAbsent(security));
            long? resultId = master ? (validMasterResult ? result : null) : document?.Id;
            if (resultId is not > 0 || (target.HasValue && resultId != target))
                return new OperationEvidence(pending, OperationOutcomeState.Unknown);

            return new OperationEvidence(pending, OperationOutcomeState.Committed, resultId)
            {
                Sale = document?.Sale,
                SalesPost = document?.SalesPost,
                Receipt = document?.Receipt,
                ReceiptPost = document?.ReceiptPost,
                Security = securityResult
            };
        });
    }

    private static bool MatchesRejection(PendingOperation pending, RecoveryCertificate certificate) =>
        certificate.RejectionCode switch
        {
            "Catalog.ConcurrencyConflict" => pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal)
                && certificate.CaseId == $"rv-conflict-{pending.OperationId:D}",
            "Security.RevisionConflict" => SecurityOperations.IsVersionedMutation(pending.Kind)
                && certificate.CaseId == $"security-conflict-{pending.OperationId:D}",
            _ => false
        };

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

    private static SecurityWriteResult? SecurityResult(string kind, JsonElement security) =>
        ReadFields.Object(security, fields =>
        {
            long revision = SecurityReadCodec.NonnegativeInt64(fields.Required("revision"));
            bool changed = fields.Boolean("changed");
            long? relatedRevision = OptionalCount(fields.Optional("relatedRevision"));
            long? addedCount = OptionalCount(fields.Optional("addedCount"));
            if (addedCount is > int.MaxValue)
                return null;
            var result = new SecurityWriteResult(revision, changed, relatedRevision, (int?)addedCount);
            return MatchesSecurityShape(kind, result) ? result : null;
        });

    private static bool MatchesSecurityShape(string kind, SecurityWriteResult result) =>
        kind.EndsWith(".Import", StringComparison.Ordinal) == result.AddedCount.HasValue
        && (kind == "Security.User.SetMembership") == result.RelatedRevision.HasValue;

    private static long? OptionalCount(JsonElement value) =>
        IsAbsent(value) ? null : SecurityReadCodec.NonnegativeInt64(value);
}

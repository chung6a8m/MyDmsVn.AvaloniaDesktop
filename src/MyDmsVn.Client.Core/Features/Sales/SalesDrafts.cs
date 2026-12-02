using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.Sales;

public sealed class SalesDrafts(IConditionalLocalDraftStore store)
{
    private const int FormatVersion = 1;

    private sealed record Payload(int Version, SalesEdit Edit);

    private static readonly JsonSerializerOptions Format = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public async Task<SalesEdit?> ReadAsync(DraftScope scope, string key, CancellationToken cancellationToken)
    {
        var draft = await store.ReadAsync(scope, key, cancellationToken).ConfigureAwait(false);
        if (draft is null)
            return null;
        try
        {
            var data = JsonSerializer.Deserialize<Payload>(draft.RawContent, Format);
            if (data is not { Version: FormatVersion, Edit: { } edit } || draft.Scope != scope
                || draft.DocumentKey != key || draft.ServerId != ServerId(edit) || draft.ServerVersion != edit.OriginalVersion)
                throw new JsonException("The Sales draft has an unsupported format or mismatched baseline.");
            ValidateFormat(edit, scope);
            return edit with { Lines = Array.AsReadOnly(edit.Lines.ToArray()) };
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new IOException("The Sales draft cannot be read.", error);
        }
    }

    public Task<bool> TrySaveAsync(DraftScope scope, string key, SalesEdit? expected, SalesEdit edit, CancellationToken cancellationToken) =>
        store.TrySaveAsync(ToLocalDraft(scope, key, edit),
            expected is null ? null : ToLocalDraft(scope, key, expected), cancellationToken);

    internal static LocalDraft ToLocalDraft(DraftScope scope, string key, SalesEdit edit)
    {
        ValidateFormat(edit, scope);
        var raw = JsonSerializer.Serialize(new Payload(FormatVersion, edit), Format);
        return new LocalDraft(scope, key, raw, ServerId(edit), edit.OriginalVersion);
    }

    private static string? ServerId(SalesEdit edit) => edit.SaleId?.ToString(CultureInfo.InvariantCulture);

    private static void ValidateFormat(SalesEdit edit, DraftScope scope)
    {
        _ = CultureInfo.GetCultureInfo(edit.CultureName);
        if (edit.Lines is null || edit.Lines.Any(line => line is null || line.LineId == Guid.Empty
                || line.Quantity is null || line.UnitPrice is null)
            || edit.Lines.Select(line => line.LineId).Distinct().Count() != edit.Lines.Count
            || (edit.SaleId.HasValue ? edit.SaleId <= 0 || !WriteIntent.IsRowVersion(edit.OriginalVersion) : edit.OriginalVersion is not null)
            || (edit.PendingIdentity is null && edit.PendingSubmission is not null))
            throw new ArgumentException("Invalid Sales draft.");

        if (edit.PendingIdentity is not { } identity)
            return;

        identity.Validate();
        bool submissionMatches = identity.Kind == "Sales.Post"
            ? edit.PendingSubmission is null && !edit.IsPosted
            : edit.PendingSubmission is { } submitted && submitted.SaleId == edit.SaleId
                && submitted.OriginalVersion == edit.OriginalVersion
                && identity.Kind == (edit.SaleId.HasValue ? "Sales.Update" : "Sales.Create");
        if (identity.Origin != scope.Origin || identity.ActorUserId != scope.ActorUserId
            || identity.Protocol != "web5-resolution-v1" || identity.TargetId != edit.SaleId || !submissionMatches)
            throw new ArgumentException("The operation does not belong to this Sales draft.");
    }
}

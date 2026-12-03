using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.Client.Core.Features.GoodsReceipts;

public sealed class ReceiptDrafts(IConditionalLocalDraftStore store)
{
    public const string KeyPrefix = "receipt:";
    private const int FormatVersion = 1;
    private sealed record Payload(int Version, ReceiptEdit Edit);

    private static readonly JsonSerializerOptions Format = new()
    {
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public async Task<ReceiptEdit?> ReadAsync(DraftScope scope, string key, CancellationToken cancellationToken)
    {
        ValidateKey(key);
        var draft = await store.ReadAsync(scope, key, cancellationToken).ConfigureAwait(false);
        if (draft is null)
            return null;
        try
        {
            var data = JsonSerializer.Deserialize<Payload>(draft.RawContent, Format);
            if (data is not { Version: FormatVersion, Edit: { } edit } || draft.Scope != scope ||
                draft.DocumentKey != key || draft.ServerId != ServerId(edit) || draft.ServerVersion != edit.OriginalVersion)
                throw new JsonException("The receipt draft format or baseline is invalid.");
            ValidateFormat(edit, scope);
            return edit with { Lines = Array.AsReadOnly(edit.Lines.ToArray()) };
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            throw new IOException("The receipt draft cannot be read.", error);
        }
    }

    public Task<bool> TrySaveAsync(DraftScope scope, string key, ReceiptEdit? expected, ReceiptEdit edit,
        CancellationToken cancellationToken)
    {
        // Correlation can only be created or cleared in the paired transaction.
        if (edit.PendingIdentity is not null || expected?.PendingIdentity is not null)
            return Task.FromResult(false);
        return store.TrySaveAsync(ToLocalDraft(scope, key, edit),
            expected is null ? null : ToLocalDraft(scope, key, expected), cancellationToken);
    }

    internal static LocalDraft ToLocalDraft(DraftScope scope, string key, ReceiptEdit edit)
    {
        ValidateKey(key);
        ValidateFormat(edit, scope);
        var raw = JsonSerializer.Serialize(new Payload(FormatVersion, edit), Format);
        return new(scope, key, raw, ServerId(edit), edit.OriginalVersion);
    }

    private static string? ServerId(ReceiptEdit edit) => edit.ReceiptId?.ToString(CultureInfo.InvariantCulture);

    private static void ValidateKey(string key)
    {
        if (!key.StartsWith(KeyPrefix, StringComparison.Ordinal) || key.Length <= KeyPrefix.Length)
            throw new ArgumentException("Invalid receipt draft key.", nameof(key));
    }

    private static void ValidateFormat(ReceiptEdit edit, DraftScope scope)
    {
        _ = CultureInfo.GetCultureInfo(edit.CultureName);
        if (edit.Lines is null || edit.Lines.Any(line => line is null || line.LineId == Guid.Empty ||
                line.Quantity is null || line.UnitCost is null) ||
            edit.Lines.Select(line => line.LineId).Distinct().Count() != edit.Lines.Count ||
            (edit.ReceiptId.HasValue ? edit.ReceiptId <= 0 || !WriteIntent.IsRowVersion(edit.OriginalVersion)
                : edit.OriginalVersion is not null) ||
            (edit.IsPosted && edit.ReceiptId is null) ||
            (edit.PendingIdentity is null && edit.PendingSubmission is not null))
            throw new ArgumentException("Invalid receipt draft.", nameof(edit));

        if (edit.PendingIdentity is not { } identity)
            return;
        identity.Validate();
        bool matchesSubmission = identity.Kind == "Receipt.Post"
            ? edit.PendingSubmission is null && edit.ReceiptId.HasValue
            : edit.PendingSubmission is { } sent && sent.ReceiptId == edit.ReceiptId &&
                sent.OriginalVersion == edit.OriginalVersion &&
                identity.Kind == (edit.ReceiptId.HasValue ? "Receipt.Update" : "Receipt.Create");
        if (!identity.RequiresReceiptDraft || identity.Origin != scope.Origin || identity.ActorUserId != scope.ActorUserId ||
            edit.IsPosted || identity.TargetId != edit.ReceiptId || !matchesSubmission)
            throw new ArgumentException("The pending operation does not belong to this receipt draft.", nameof(edit));
    }
}

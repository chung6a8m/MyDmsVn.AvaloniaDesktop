using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Products;

internal sealed partial class ProductsViewModel
{
    private EditorScope? _editorScope;
    private readonly Dictionary<EditorScope, RetainedEditor> _retainedEditors = [];
    private readonly Dictionary<EditorScope, int> _retainedReadbacks = [];

    public bool HasRetainedUnsavedChanges => _retainedEditors.Count != 0;

    public void DiscardCurrentEditor(SessionSnapshot session)
    {
        var scope = new EditorScope(session.Profile, session.Identity.UserId);
        if (_generation == session.Generation && _editorScope == scope)
            ResetEditor();
        else if (_retainedEditors.TryGetValue(scope, out var retained) && retained.Generation == session.Generation)
            _retainedEditors.Remove(scope);
    }

    private void RetainRecoveryReadback()
    {
        if (_editorScope is { } scope && CanRetryRecoveredReadback && _recoveredId is { } id)
            _retainedReadbacks[scope] = id;
    }

    private void RestoreRecoveryReadback()
    {
        if (_editorScope is not { } scope || !_retainedReadbacks.Remove(scope, out int id))
            return;
        RecoveryMessage = $"Đã xác nhận thao tác cho sản phẩm số {id}. Chọn đọc lại để xem dữ liệu máy chủ.";
        SetPendingRecoveredReadback(id);
    }

    private void RetainEditor()
    {
        if (_editorScope is not { } scope || _generation is not { } generation || !HasEditor)
            return;

        bool unidentified = _unidentifiedSubmission || _submissionAwaitingResult;
        if (!HasUnsavedChanges && ReservedOperationId is null && !unidentified && _readbackId is null)
            return;

        var edit = new ProductEdit(_original is null ? ProductWriteAction.Create : ProductWriteAction.Update,
            _original, Code ?? "", Name ?? "", Unit ?? "", IsActive);
        _retainedEditors[scope] = new RetainedEditor(generation, edit, Submitted, _errors, _needsReview,
            _submittedOperationId, _submissionReservation, unidentified, _readbackId);
    }

    private void RestoreEditor()
    {
        if (_editorScope is not { } scope || !_retainedEditors.Remove(scope, out var retained))
            return;

        _original = retained.Edit.Original;
        _needsReview = retained.NeedsReview;
        _submittedOperationId = retained.SubmittedOperationId;
        _submissionReservation = retained.SubmissionReservation;
        _unidentifiedSubmission = retained.UnidentifiedSubmission;
        _readbackId = retained.ReadbackId;
        Code = retained.Edit.Code;
        Name = retained.Edit.Name;
        Unit = retained.Edit.Unit;
        IsActive = retained.Edit.IsActive;
        Submitted = retained.Submitted;
        SetErrors(retained.Errors);
        HasEditor = true;
        EditorMessage = HasUnresolvedSubmission
            ? "Đã mở lại nội dung của tài khoản này. Kiểm tra thao tác chờ đối soát trước khi ghi tiếp."
            : "Đã mở lại nội dung của tài khoản này. Kiểm tra quyền ghi trước khi tiếp tục.";
    }

    private readonly record struct EditorScope(ConnectionProfile Profile, int UserId)
    {
        public static EditorScope? For(SessionSnapshot? session) =>
            session is null ? null : new EditorScope(session.Profile, session.Identity.UserId);
    }

    private sealed record RetainedEditor(long Generation, ProductEdit Edit, ProductEdit? Submitted,
        IReadOnlyList<ProductFieldError> Errors, bool NeedsReview, Guid? SubmittedOperationId,
        WriteReservation? SubmissionReservation, bool UnidentifiedSubmission, int? ReadbackId);
}

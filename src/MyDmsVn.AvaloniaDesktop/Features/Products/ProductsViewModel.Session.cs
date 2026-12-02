using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Products;

internal sealed partial class ProductsViewModel
{
    private EditorScope? _editorScope;
    private readonly Dictionary<EditorScope, RetainedEditor> _retainedEditors = [];

    public bool HasRetainedUnsavedChanges => _retainedEditors.Count != 0;

    public void DiscardCurrentEditor(SessionSnapshot session)
    {
        var scope = new EditorScope(session.Profile, session.Identity.UserId);
        if (_generation == session.Generation && _editorScope == scope)
            ResetEditor();
        else if (_retainedEditors.TryGetValue(scope, out var retained) && retained.Generation == session.Generation)
            _retainedEditors.Remove(scope);
    }

    private void RetainEditor()
    {
        if (_editorScope is not { } scope || _generation is not { } generation || !HasEditor)
            return;

        bool unidentified = _unidentifiedSubmission || _submissionAwaitingResult;
        if (!HasUnsavedChanges && _submittedOperationId is null && !unidentified && _readbackId is null)
            return;

        var edit = new ProductEdit(_original is null ? ProductWriteAction.Create : ProductWriteAction.Update,
            _original, Code ?? "", Name ?? "", Unit ?? "", IsActive);
        _retainedEditors[scope] = new RetainedEditor(generation, edit, Submitted, _errors, _needsReview,
            _submittedOperationId, unidentified, _readbackId);
    }

    private void RestoreEditor()
    {
        if (_editorScope is not { } scope || !_retainedEditors.Remove(scope, out var retained))
            return;

        _original = retained.Edit.Original;
        _needsReview = retained.NeedsReview;
        _submittedOperationId = retained.SubmittedOperationId;
        _unidentifiedSubmission = retained.UnidentifiedSubmission;
        _readbackId = retained.ReadbackId;
        Code = retained.Edit.Code;
        Name = retained.Edit.Name;
        Unit = retained.Edit.Unit;
        IsActive = retained.Edit.IsActive;
        Submitted = retained.Submitted;
        SetErrors(retained.Errors);
        HasEditor = true;
        EditorMessage = _submittedOperationId.HasValue || _unidentifiedSubmission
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
        bool UnidentifiedSubmission, int? ReadbackId);
}

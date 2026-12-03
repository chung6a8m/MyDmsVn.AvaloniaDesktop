using System.Globalization;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Shared;

internal interface IDocumentGridLine
{
    Guid LineId { get; }
    int? ProductId { get; }
    string ProductText { get; }
    CultureInfo Culture { get; }
    DocumentNumberEditor QuantityEditor { get; }
    DocumentNumberEditor PriceEditor { get; }
    string PriceLabel { get; }
    string PriceField { get; }
    void ApplyProduct(Product product);
}

// Keep the text and caret through visual recycling. The raw snapshot is updated on input,
// while the grid's display binding is refreshed only after releasing the TextBox.
internal sealed class DocumentNumberEditor(Func<string> getText, Action<string> setText,
    Func<string, bool> validates, Action refresh)
{
    private string? _original;
    private int _originalCaret;
    public string RawText => getText();
    public int Caret { get; private set; }
    public bool IsEditing => _original is not null;
    public bool IsComposing { get; private set; }
    public bool HasValidationError { get; private set; }

    public void Begin(int caret)
    {
        _original = RawText;
        Caret = _originalCaret = Math.Clamp(caret, 0, RawText.Length);
    }

    public void UpdateRaw(string text, int caret, bool composing)
    {
        Caret = Math.Clamp(caret, 0, text.Length);
        IsComposing = composing;
        setText(text);
    }

    public bool CheckCommit()
    {
        if (IsComposing)
            return false;
        HasValidationError = !validates(RawText);
        return !HasValidationError;
    }

    internal void FinishIfValid()
    {
        if (IsEditing && CheckCommit())
            Finish(cancel: false);
    }

    public void Finish(bool cancel)
    {
        if (cancel && _original is { } previous)
            UpdateRaw(previous, _originalCaret, composing: false);
        _original = null;
        IsComposing = false;
        HasValidationError = false;
        refresh();
    }
}

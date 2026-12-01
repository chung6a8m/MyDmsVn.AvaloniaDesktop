using System.Globalization;

namespace GridLookupDock.Spike.Editing;

public enum EditResult { Committed, Invalid, PendingComposition }

public sealed class EditCellController(decimal initialValue, CultureInfo culture)
{
    private string _originalText = initialValue.ToString(culture);
    private int _originalCaret;
    public decimal Value { get; private set; } = initialValue;
    public string RawText { get; private set; } = initialValue.ToString(culture);
    public int Caret { get; private set; }
    public bool IsEditing { get; private set; }
    public bool IsComposing { get; private set; }
    public int CommitCount { get; private set; }

    public void Begin(string originalText, int originalCaret)
    {
        if (IsEditing) return;
        RawText = _originalText = originalText;
        Caret = _originalCaret = Math.Clamp(originalCaret, 0, originalText.Length);
        IsEditing = true;
    }

    public void UpdateRaw(string text, int caret, bool composing)
    {
        if (!IsEditing) throw new InvalidOperationException("Begin the edit before updating text.");
        RawText = text;
        Caret = Math.Clamp(caret, 0, text.Length);
        IsComposing = composing;
    }

    public EditResult Validate(CultureInfo culture, out decimal value)
    {
        value = default;
        if (IsComposing) return EditResult.PendingComposition;
        if (RawText.EndsWith(culture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal))
            return EditResult.Invalid;
        const NumberStyles styles = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        return decimal.TryParse(RawText, styles, culture, out value) ? EditResult.Committed : EditResult.Invalid;
    }

    public EditResult Commit(CultureInfo culture)
    {
        if (!IsEditing) return EditResult.Committed;
        var result = Validate(culture, out var value);
        if (result == EditResult.Committed)
        {
            Value = value;
            IsEditing = false;
            CommitCount++;
        }
        return result;
    }

    public void Cancel()
    {
        if (!IsEditing) return;
        RawText = _originalText;
        Caret = _originalCaret;
        IsComposing = false;
        IsEditing = false;
    }
}

using System.Globalization;

namespace GridLookupDock.Spike.Editing;

public enum EditResult { Committed, Invalid, PendingComposition }
public enum SalesNumber { Quantity, UnitPrice }

public sealed class EditCellController
{
    private readonly SalesNumber _field;
    private string _originalText;
    private int _originalCaret;
    public decimal Value { get; private set; }
    public string RawText { get; private set; }
    public int Caret { get; private set; }
    public bool IsEditing { get; private set; }
    public bool IsComposing { get; private set; }
    public bool HasValidationError { get; private set; }
    public int CommitCount { get; private set; }

    public EditCellController(decimal initialValue, CultureInfo culture, SalesNumber field = SalesNumber.Quantity)
    {
        _field = field;
        Value = decimal.Round(initialValue, 4);
        if (Value != initialValue || !InRange(Value)) throw new ArgumentOutOfRangeException(nameof(initialValue));
        RawText = _originalText = Value.ToString(culture);
    }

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

    // The significant fraction and magnitude bounds together fit in a decimal without rounding.
    private bool TryValue(CultureInfo culture, out decimal value)
    {
        value = default;
        var raw = RawText.AsSpan();
        var separator = culture.NumberFormat.NumberDecimalSeparator.AsSpan();
        var index = raw.IndexOf(separator, StringComparison.Ordinal);
        if (index >= 0)
        {
            var fraction = raw[(index + separator.Length)..];
            if (fraction.IsEmpty || fraction.ContainsAnyExceptInRange('0', '9')) return false;
            var significant = fraction.TrimEnd('0').Length;
            if (significant > 4) return false;
            // Keep a zero for e.g. ",0000" while removing redundant scale from the stored value.
            raw = raw[..(index + separator.Length + Math.Max(1, significant))];
        }
        const NumberStyles styles = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign;
        return !raw.Contains('\0') && decimal.TryParse(raw, styles, culture, out value) && InRange(value);
    }

    private bool InRange(decimal value) => _field == SalesNumber.Quantity
        ? value is > 0m and <= 99999999999999.9999m
        : value is >= 0m and <= 999999999999999.9999m;

    public EditResult CheckCommit(CultureInfo culture)
    {
        if (IsComposing) return EditResult.PendingComposition;
        HasValidationError = !TryValue(culture, out _);
        return HasValidationError ? EditResult.Invalid : EditResult.Committed;
    }

    public EditResult Commit(CultureInfo culture)
    {
        if (!IsEditing) return EditResult.Committed;
        if (IsComposing) return EditResult.PendingComposition;
        HasValidationError = !TryValue(culture, out var value);
        if (HasValidationError) return EditResult.Invalid;
        Value = value;
        IsEditing = false;
        CommitCount++;
        return EditResult.Committed;
    }

    public void Cancel()
    {
        if (!IsEditing) return;
        RawText = _originalText;
        Caret = _originalCaret;
        IsComposing = false;
        HasValidationError = false;
        IsEditing = false;
    }
}

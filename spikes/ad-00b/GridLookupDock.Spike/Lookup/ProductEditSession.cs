using GridLookupDock.Spike.Editing;

namespace GridLookupDock.Spike.Lookup;

// One instance per grid edit. Its private search controller fences provider requests independently
// of the document toolbar and other edits, even when the grid recycles the same TextBox.
public sealed class ProductEditSession
{
    private readonly LookupController _search;
    internal SalesLineVm Row { get; }
    public Guid LineId => Row.LineId;
    public string PendingText { get; private set; }
    public ProductOption? Highlighted { get; private set; }
    public ProductOption? Candidate { get; private set; }
    public IReadOnlyList<ProductOption> Items => _search.Items;
    public bool IsLoading => _search.IsLoading;
    public bool IsPopupOpen { get; private set; }
    public string? Error { get; private set; }
    public string SearchStatus => _search.Status;
    internal bool IsEnded { get; private set; }
    internal long QueryGeneration => _search.Generation;
    internal event Action? Changed;

    internal ProductEditSession(SalesLineVm row, IProductLookup provider)
    {
        Row = row;
        PendingText = row.ProductText;
        _search = new LookupController(provider);
    }

    internal async Task SearchAsync(string text)
    {
        if (IsEnded) return;
        PendingText = text;
        Highlighted = Candidate = null;
        Error = null;
        IsPopupOpen = true;
        var request = _search.QueryAsync(text);
        long generation = QueryGeneration;
        Changed?.Invoke();
        await request;
        if (!IsEnded && IsPopupOpen && QueryGeneration == generation) Changed?.Invoke();
    }

    internal void MoveHighlight(int step)
    {
        if (IsEnded || !IsPopupOpen || Items.Count == 0) return;
        int index = -1;
        for (int i = 0; i < Items.Count; i++)
            if (ReferenceEquals(Items[i], Highlighted)) index = i;
        if (index < 0) index = step > 0 ? 0 : Items.Count - 1;
        else index = Math.Clamp(index + step, 0, Items.Count - 1);
        Highlighted = Items[index];
        Error = null;
        Changed?.Invoke();
    }

    internal bool Stage(ProductOption? clicked)
    {
        if (IsEnded) return false;
        Candidate = null;
        var chosen = clicked ?? Highlighted;
        if (chosen is not null)
        {
            if (chosen.ProductId > 0 && Items.Any(option => ReferenceEquals(option, chosen)))
                Candidate = chosen;
        }
        else if (Row.ProductId > 0 && PendingText == Row.ProductText)
        {
            return true;
        }
        else if (!IsLoading && PendingText.Trim() is { Length: > 0 } text)
        {
            var matches = Items.Where(option => option.ProductId > 0 &&
                (string.Equals(option.Code, text, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(option.Name, text, StringComparison.OrdinalIgnoreCase))).Take(2).ToArray();
            if (matches.Length == 1) Candidate = matches[0];
        }

        Error = Candidate is null ? "Chọn một kết quả sản phẩm hợp lệ trước khi chuyển ô." : null;
        Changed?.Invoke();
        return Candidate is not null;
    }

    internal void Reset()
    {
        _search.Reset();
        PendingText = Row.ProductText;
        Highlighted = Candidate = null;
        Error = null;
        IsPopupOpen = false;
        Changed?.Invoke();
    }

    internal void End()
    {
        if (IsEnded) return;
        IsEnded = true;
        _search.Reset();
        _search.Dispose();
        Highlighted = Candidate = null;
        Error = null;
        IsPopupOpen = false;
        Changed?.Invoke();
    }
}

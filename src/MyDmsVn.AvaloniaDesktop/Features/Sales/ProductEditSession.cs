using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

// This session is bound to one realized editor and one row. A query may finish
// after cancellation, so publish its results only if the generation still matches.
internal sealed class ProductEditSession(SalesLineViewModel row, IProductReader reader)
{
    private CancellationTokenSource? _request;
    private bool _hasCompleteResults;

    public SalesLineViewModel Row { get; } = row;
    public Guid LineId => Row.LineId;
    public string PendingText { get; private set; } = row.ProductText;
    public Product? Highlighted { get; private set; }
    public Product? Candidate { get; private set; }
    public IReadOnlyList<Product> Items { get; private set; } = [];
    public bool IsPopupOpen { get; private set; }
    public string? Error { get; private set; }
    public string SearchStatus { get; private set; } = "";
    public bool IsEnded { get; private set; }
    public long QueryGeneration { get; private set; }
    public event Action? Changed;

    public async Task SearchAsync(string text)
    {
        if (IsEnded)
            return;
        long generation = ++QueryGeneration;
        _request?.Cancel();
        using var request = new CancellationTokenSource();
        _request = request;
        PendingText = text;
        Highlighted = Candidate = null;
        Items = [];
        _hasCompleteResults = false;
        Error = null;
        IsPopupOpen = true;
        SearchStatus = "Đang tìm…";
        Changed?.Invoke();

        try
        {
            var query = text.Trim();
            if (query.Length > 256)
            {
                SearchStatus = "Từ khóa tối đa 256 ký tự.";
                return;
            }
            var page = await reader.ListProductsAsync(new CatalogQuery(query), request.Token);
            if (generation == QueryGeneration)
            {
                Items = page.Items.Where(product => product.Id > 0 && product.IsActive).ToArray();
                // Count the wire page before filtering inactive or invalid product entries.
                _hasCompleteResults = page.TotalCount == page.Items.Count;
                SearchStatus = !_hasCompleteResults
                    ? "Thu hẹp từ khóa hoặc chọn trong các kết quả đang hiển thị."
                    : Items.Count == 0 ? "Không có sản phẩm phù hợp." : "";
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // The newer edit owns the popup.
        }
        catch (OperationCanceledException)
        {
            if (generation == QueryGeneration)
                SearchStatus = "Phiên kết nối đã thay đổi.";
        }
        catch (ArgumentException)
        {
            if (generation == QueryGeneration)
                SearchStatus = "Từ khóa không hợp lệ.";
        }
        catch (ClientApiException exception)
        {
            if (generation == QueryGeneration)
                SearchStatus = exception.Failure is ApiFailure.NoSession or ApiFailure.Unauthorized
                    ? "Đăng nhập để tìm sản phẩm." : "Không thể tải danh sách sản phẩm.";
        }
        finally
        {
            if (generation == QueryGeneration)
            {
                _request = null;
                Changed?.Invoke();
            }
        }
    }

    public void MoveHighlight(int step)
    {
        if (!IsPopupOpen || Items.Count == 0)
            return;
        int index = -1;
        for (int i = 0; i < Items.Count; i++)
            if (ReferenceEquals(Items[i], Highlighted))
                index = i;
        if (index < 0)
            index = step > 0 ? 0 : Items.Count - 1;
        else
            index = Math.Clamp(index + step, 0, Items.Count - 1);
        Highlighted = Items[index];
        Error = null;
        Changed?.Invoke();
    }

    public bool Stage(Product? clicked)
    {
        if (IsEnded)
            return false;
        Candidate = null;
        var chosen = clicked ?? Highlighted;
        if (chosen is not null)
        {
            if (Items.Any(item => ReferenceEquals(item, chosen)))
                Candidate = chosen;
        }
        else if (Row.ProductId > 0 && PendingText == Row.ProductText)
        {
            return true;
        }
        else if (_hasCompleteResults && PendingText.Trim() is { Length: > 0 } text)
        {
            var matches = Items.Where(product =>
                string.Equals(product.Code, text, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(product.Name, text, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            if (matches.Length == 1)
                Candidate = matches[0];
        }

        Error = Candidate is null ? "Chọn một kết quả sản phẩm hợp lệ trước khi chuyển ô." : null;
        Changed?.Invoke();
        return Candidate is not null;
    }

    public void Reset()
    {
        ++QueryGeneration;
        _request?.Cancel();
        _request = null;
        PendingText = Row.ProductText;
        Highlighted = Candidate = null;
        Items = [];
        _hasCompleteResults = false;
        Error = null;
        IsPopupOpen = false;
        Changed?.Invoke();
    }

    public void End()
    {
        IsEnded = true;
        Reset();
    }
}

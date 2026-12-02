using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed class SalesLineViewModel : ObservableObject
{
    private SalesRawLine _raw;

    public SalesLineViewModel(SalesRawLine raw, CultureInfo culture)
    {
        _raw = raw;
        Culture = culture;
        Qty = new SalesNumberEditor(this, isQuantity: true);
        UnitPrice = new SalesNumberEditor(this, isQuantity: false);
    }

    public SalesRawLine Raw => _raw;
    public Guid LineId => _raw.LineId;
    public int? ProductId => _raw.ProductId;
    public string ProductCode => _raw.ProductCode ?? "";
    public string ProductName => _raw.ProductName ?? "";
    public string Unit => _raw.Unit ?? "";
    public string ProductText => ProductCode.Length > 0 ? ProductCode :
        ProductId?.ToString(CultureInfo.InvariantCulture) ?? "";
    public CultureInfo Culture { get; }
    public SalesNumberEditor Qty { get; }
    public SalesNumberEditor UnitPrice { get; }
    public string QtyText => _raw.Quantity;
    public string UnitPriceText => _raw.UnitPrice;
    public bool Gift
    {
        get => _raw.IsGift;
        set
        {
            if (Change(_raw with { IsGift = value }))
                OnPropertyChanged();
        }
    }

    public void ApplyProduct(Product product)
    {
        if (!Change(_raw with
            {
                ProductId = product.Id, ProductCode = product.Code, ProductName = product.Name, Unit = product.Unit,
            }))
            return;
        OnPropertyChanged(nameof(ProductId));
        OnPropertyChanged(nameof(ProductCode));
        OnPropertyChanged(nameof(ProductName));
        OnPropertyChanged(nameof(Unit));
        OnPropertyChanged(nameof(ProductText));
    }

    public void SetServerLineId(long? saleLineId) => Change(_raw with { SaleLineId = saleLineId });

    internal void SetNumber(bool quantity, string text) =>
        Change(quantity ? _raw with { Quantity = text } : _raw with { UnitPrice = text });

    internal void RefreshNumber(bool quantity) => OnPropertyChanged(quantity ? nameof(QtyText) : nameof(UnitPriceText));

    private bool Change(SalesRawLine next) => SetProperty(ref _raw, next, nameof(Raw));
}

// Keep the text and caret through visual recycling. The raw snapshot is updated on input,
// while the grid's display binding is refreshed only after releasing the TextBox.
internal sealed class SalesNumberEditor(SalesLineViewModel row, bool isQuantity)
{
    private string? _original;
    private int _originalCaret;
    public string RawText => isQuantity ? row.QtyText : row.UnitPriceText;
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
        row.SetNumber(isQuantity, text);
    }

    public bool CheckCommit()
    {
        if (IsComposing)
            return false;
        HasValidationError = isQuantity
            ? !SalesEdit.TryParseQuantity(RawText, row.Culture, out _)
            : !SalesEdit.TryParseUnitPrice(RawText, row.Culture, out _);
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
        row.RefreshNumber(isQuantity);
    }
}

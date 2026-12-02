using System.Globalization;
using GridLookupDock.Spike.Lookup;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GridLookupDock.Spike.Editing;

public sealed class SalesLineVm : ObservableObject
{
    private bool _gift;
    private ProductOption _product;

    public SalesLineVm(int productId, string unit, decimal qty = 1m, decimal unitPrice = 0m,
        bool gift = false, CultureInfo? culture = null)
    {
        _product = new ProductOption(productId, "", "", unit);
        _gift = gift;
        Culture = culture ?? CultureInfo.GetCultureInfo("vi-VN");
        Qty = new EditCellController(qty, Culture);
        UnitPrice = new EditCellController(unitPrice, Culture, SalesNumber.UnitPrice);
    }

    public Guid LineId { get; } = Guid.NewGuid();
    public long SaleLineId { get; init; }
    public int ProductId => _product.ProductId;
    public string ProductCode { get => _product.Code; init => _product = _product with { Code = value }; }
    public string ProductName { get => _product.Name; init => _product = _product with { Name = value }; }
    public string Unit => _product.Unit;
    public string ProductText => ProductCode.Length > 0 ? ProductCode :
        ProductId > 0 ? ProductId.ToString(CultureInfo.InvariantCulture) : "";
    public CultureInfo Culture { get; }
    public EditCellController Qty { get; }
    public EditCellController UnitPrice { get; }
    public string QtyText => Qty.RawText;
    public string UnitPriceText => UnitPrice.RawText;
    public bool Gift { get => _gift; set => SetProperty(ref _gift, value); }

    public void ApplyProduct(ProductOption product)
    {
        if (product.ProductId <= 0) throw new ArgumentOutOfRangeException(nameof(product));
        if (_product == product) return;
        _product = product;
        OnPropertyChanged(nameof(ProductId));
        OnPropertyChanged(nameof(ProductCode));
        OnPropertyChanged(nameof(ProductName));
        OnPropertyChanged(nameof(Unit));
        OnPropertyChanged(nameof(ProductText));
    }

    public void RefreshDisplay(EditCellController cell) =>
        OnPropertyChanged(ReferenceEquals(cell, Qty) ? nameof(QtyText) : nameof(UnitPriceText));
}

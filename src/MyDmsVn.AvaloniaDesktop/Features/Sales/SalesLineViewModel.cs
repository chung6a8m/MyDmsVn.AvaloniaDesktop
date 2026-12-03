using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.Sales;

internal sealed class SalesLineViewModel : ObservableObject, IDocumentGridLine
{
    private SalesRawLine _raw;

    public SalesLineViewModel(SalesRawLine raw, CultureInfo culture)
    {
        _raw = raw;
        Culture = culture;
        Qty = new DocumentNumberEditor(() => QtyText, text => SetNumber(true, text),
            text => SalesEdit.TryParseQuantity(text, Culture, out _), () => RefreshNumber(true));
        UnitPrice = new DocumentNumberEditor(() => UnitPriceText, text => SetNumber(false, text),
            text => SalesEdit.TryParseUnitPrice(text, Culture, out _), () => RefreshNumber(false));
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
    public DocumentNumberEditor Qty { get; }
    public DocumentNumberEditor UnitPrice { get; }
    DocumentNumberEditor IDocumentGridLine.QuantityEditor => Qty;
    DocumentNumberEditor IDocumentGridLine.PriceEditor => UnitPrice;
    string IDocumentGridLine.PriceLabel => "Đơn giá";
    string IDocumentGridLine.PriceField => "UnitPrice";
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

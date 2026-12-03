using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;

internal sealed class ReceiptLineViewModel : ObservableObject, IDocumentGridLine
{
    private ReceiptRawLine _raw;

    public ReceiptLineViewModel(ReceiptRawLine raw, CultureInfo culture)
    {
        _raw = raw;
        Culture = culture;
        QuantityEditor = new DocumentNumberEditor(() => Quantity,
            text => Change(_raw with { Quantity = text }),
            text => ReceiptEdit.TryParseQuantity(text, culture, out _), () => OnPropertyChanged(nameof(Quantity)));
        PriceEditor = new DocumentNumberEditor(() => UnitCost,
            text => Change(_raw with { UnitCost = text }),
            text => ReceiptEdit.TryParseUnitCost(text, culture, out _), () => OnPropertyChanged(nameof(UnitCost)));
    }

    public ReceiptRawLine Raw => _raw;
    public Guid LineId => _raw.LineId;
    public int? ProductId => _raw.ProductId;
    public string ProductText => _raw.ProductCode ?? ProductId?.ToString(CultureInfo.InvariantCulture) ?? "";
    public string ProductName => _raw.ProductName ?? "";
    public string Unit => _raw.Unit ?? "";
    public string Quantity => _raw.Quantity;
    public string UnitCost => _raw.UnitCost;
    public CultureInfo Culture { get; }
    public DocumentNumberEditor QuantityEditor { get; }
    public DocumentNumberEditor PriceEditor { get; }
    public string PriceLabel => "Đơn giá vốn";
    public string PriceField => "UnitCost";

    public void ApplyProduct(Product product)
    {
        if (!Change(_raw with
            {
                ProductId = product.Id, ProductCode = product.Code, ProductName = product.Name, Unit = product.Unit,
            }))
            return;
        OnPropertyChanged(nameof(ProductId));
        OnPropertyChanged(nameof(ProductText));
        OnPropertyChanged(nameof(ProductName));
        OnPropertyChanged(nameof(Unit));
    }

    private bool Change(ReceiptRawLine next) => SetProperty(ref _raw, next, nameof(Raw));
}

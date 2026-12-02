using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GridLookupDock.Spike.Editing;

public sealed class SalesLineVm : ObservableObject
{
    private bool _gift;

    public SalesLineVm(int productId, string unit, decimal qty = 1m, decimal unitPrice = 0m,
        bool gift = false, CultureInfo? culture = null)
    {
        ProductId = productId;
        Unit = unit;
        _gift = gift;
        Culture = culture ?? CultureInfo.GetCultureInfo("vi-VN");
        Qty = new EditCellController(qty, Culture);
        UnitPrice = new EditCellController(unitPrice, Culture, SalesNumber.UnitPrice);
    }

    public Guid LineId { get; } = Guid.NewGuid();
    public long SaleLineId { get; init; }
    public int ProductId { get; }
    public string ProductCode { get; init; } = "";
    public string ProductName { get; init; } = "";
    public string Unit { get; }
    public CultureInfo Culture { get; }
    public EditCellController Qty { get; }
    public EditCellController UnitPrice { get; }
    public string QtyText => Qty.RawText;
    public string UnitPriceText => UnitPrice.RawText;
    public bool Gift { get => _gift; set => SetProperty(ref _gift, value); }

    public void RefreshDisplay(EditCellController cell) =>
        OnPropertyChanged(ReferenceEquals(cell, Qty) ? nameof(QtyText) : nameof(UnitPriceText));
}

using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Reads;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class ReceiptGridTests
{
    [AvaloniaFact]
    public void ChoosingProductInNestedGridPreservesReceiptAmountsAndLineIdentity()
    {
        var raw = new ReceiptRawLine(Guid.NewGuid(), 123, null, null, null, null, "1,2345", "9,8765");
        var row = new ReceiptLineViewModel(raw, CultureInfo.GetCultureInfo("vi-VN"));
        var view = ReceiptEditorView.CreateGrid(new ObservableCollection<ReceiptLineViewModel> { row }, new Reader());
        var window = new Window { Content = view, Width = 850, Height = 440 };
        try
        {
            window.Show();
            Pump();
            Assert.Equal(DataGridVisualLayoutMode.Nested, view.Grid.VisualLayoutMode);
            Assert.Equal("Đơn giá vốn", view.Grid.Columns[3].Header);
            Assert.DoesNotContain(view.Grid.Columns, column => column is DataGridCheckBoxColumn);
            view.BeginProductEdit(row);
            Pump();
            window.KeyTextInput("T");
            Pump();
            KeyPress(Key.Down);
            KeyPress(Key.Enter);
            Pump();
            Assert.Equal(raw with { ProductId = 7, ProductCode = "TEA", ProductName = "Trà", Unit = "Hộp" }, row.Raw);
        }
        finally
        {
            window.Close();
        }

        void KeyPress(Key key)
        {
            window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
            window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            Pump();
        }

        void Pump()
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
        }
    }

    private sealed class Reader : IProductReader
    {
        public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken = default)
        {
            Assert.Equal("T", query.Search);
            return Task.FromResult(new ReadPage<Product>([new(7, "TEA", "Trà", true, "Hộp", null)], 1, 25, 1));
        }
    }
}

using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using GridLookupDock.Spike.Lookup;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Views;

public partial class SalesDocumentView : UserControl
{
    public SalesDocumentView() => InitializeComponent();

    public SalesDocumentView(DocumentSession session, Action floatDocument,
        DataGridVisualLayoutMode renderer = DataGridVisualLayoutMode.Virtualized, GridFixture fixture = GridFixture.Stress) : this()
    {
        FloatDocument.Click += (_, _) => floatDocument();
        var view = new SalesGridView(session.Lines, renderer, fixture);
        GridHost.Content = view;
        var flyout = (Flyout)FindProduct.Flyout!;
        var lookup = (ProductLookupView)flyout.Content!;
        lookup.DataContext = session.Lookup;
        flyout.Opened += (_, _) => lookup.FindControl<TextBox>("ProductFilter")?.Focus();
        lookup.ProductChosen += ChooseProduct;
        AttachedToVisualTree += (_, _) =>
        {
            UpdateCount();
            session.Lines.CollectionChanged += LinesChanged;
        };
        DetachedFromVisualTree += (_, _) => session.Lines.CollectionChanged -= LinesChanged;

        void ChooseProduct(ProductOption product)
        {
            var line = session.AddLine(product.ProductId, product.Unit, productCode: product.Code, productName: product.Name);
            flyout.Hide();
            var grid = view.Grid;
            grid.SelectedItem = line;
            grid.CurrentColumn = grid.Columns[2];
            grid.ScrollIntoView(line, grid.CurrentColumn);
            Dispatcher.UIThread.Post(() => grid.Focus(), DispatcherPriority.Input);
        }

        void LinesChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateCount();
        void UpdateCount() => LineCount.Text = $"{session.Lines.Count:N0} dòng";
    }
}

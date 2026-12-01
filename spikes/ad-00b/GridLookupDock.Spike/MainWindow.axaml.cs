using Avalonia.Controls;
using GridLookupDock.Spike.Lookup;

namespace GridLookupDock.Spike;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var lookup = new LookupController(new SyntheticProductLookup());
        DataContext = lookup;
        Closed += (_, _) => lookup.Dispose();
    }
}

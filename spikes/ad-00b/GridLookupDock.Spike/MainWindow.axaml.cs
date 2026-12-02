using Avalonia.Controls;
using Avalonia.Styling;
using Dock.Avalonia.Controls;
using GridLookupDock.Spike.Diagnostics;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike;

public partial class MainWindow : Window
{
    private readonly DockFactory _factory;

    private readonly LaunchOptions _options;

    public MainWindow() : this(LaunchOptions.Default) { }

    public MainWindow(LaunchOptions options)
    {
        if (options.Renderer != DataGridVisualLayoutMode.Nested || options.Rows is < 1 or > 10_000)
            throw new ArgumentException("The document editor requires Nested and 1..10000 fixture rows.", nameof(options));
        _options = options;
        InitializeComponent();
        ToggleTheme.Click += (_, _) =>
            RequestedThemeVariant = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        var first = Seed(options.Rows);
        var second = Seed(options.Fixture == GridFixture.Sales ? options.Rows : Math.Min(options.Rows, 2));
        _factory = new DockFactory(BuildDocument);
        var root = _factory.CreateWorkspace(first, second);
        WorkspaceHost.Content = new DockControl
        {
            Factory = _factory,
            Layout = root,
            InitializeFactory = false,
            InitializeLayout = false
        };
        var snapshotDirectory = Environment.GetEnvironmentVariable("AD00D_SNAPSHOT_DIR")
            ?? Environment.GetEnvironmentVariable("AD00C_SNAPSHOT_DIR");
        if (options.Report is null && snapshotDirectory is { Length: > 0 } directory)
            new InteractiveSnapshots(this, [first, second], () => _factory.CaptureLayout(root)).Observe(directory);
        WorkspaceLayout? saved = null;
        SaveLayout.Click += (_, _) =>
        {
            try
            {
                saved = _factory.CaptureLayout(root);
                RestoreLayout.IsEnabled = true;
                LayoutStatus.Text = "Đã ghi nhớ bố cục trong phiên này.";
            }
            catch (InvalidOperationException)
            {
                saved = null;
                RestoreLayout.IsEnabled = false;
                LayoutStatus.Text = "Chỉ ghi nhớ được các tab chính và từng chứng từ tách riêng.";
            }
        };
        RestoreLayout.Click += (_, _) =>
        {
            if (saved is null)
                return;
            try
            {
                _factory.RestoreLayout(root, saved);
                LayoutStatus.Text = "Đã khôi phục bố cục.";
            }
            catch (InvalidOperationException)
            {
                LayoutStatus.Text = "Các chứng từ đang mở đã thay đổi. Hãy ghi nhớ lại bố cục.";
            }
        };
        Closed += (_, _) =>
        {
            root.ExitWindows.Execute(null);
            first.Dispose();
            second.Dispose();
        };
    }

    private Control BuildDocument(DocumentSession session) =>
        new SalesDocumentView(session, () => _factory.FloatDockable(_factory.Documents[session.DocumentId]), _options.Renderer, _options.Fixture);

    private DocumentSession Seed(int count)
    {
        var session = new DocumentSession(Guid.NewGuid(), editorCulture: _options.EditorCulture);
        for (var i = 0; i < count; i++)
        {
            if (_options.Fixture == GridFixture.Stress)
            {
                session.AddLine(101, "Gói", qty: i % 5 + 1, unitPrice: 12500m, gift: i % 2 == 1);
                continue;
            }

            bool coffee = i % 3 != 2;
            session.AddLine(coffee ? 101 : 208, coffee ? "Gói" : "Hộp",
                qty: i % 5 + 1.25m, unitPrice: i % 2 == 0 ? 0m : 12500.5m, gift: i % 2 == 1,
                productCode: coffee ? "CF-01" : "TR-02",
                productName: coffee ? "Cà phê rang xay nguyên chất đóng gói dùng thử tại cửa hàng" : "Trà",
                saleLineId: i % 2 == 0 ? 9_007_199_254_740_993L + i : 0);
        }
        return session;
    }
}

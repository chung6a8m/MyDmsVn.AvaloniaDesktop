using Avalonia.Controls;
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
        _options = options;
        InitializeComponent();
        var first = Seed(10_000);
        var second = Seed(2);
        _factory = new DockFactory(BuildDocument);
        var root = _factory.CreateWorkspace(first, second);
        WorkspaceHost.Content = new DockControl
        {
            Factory = _factory,
            Layout = root,
            InitializeFactory = false,
            InitializeLayout = false
        };
        if (options.Report is null && Environment.GetEnvironmentVariable("AD00C_SNAPSHOT_DIR") is { Length: > 0 } directory)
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
        new SalesDocumentView(session, () => _factory.FloatDockable(_factory.Documents[session.DocumentId]), _options.Renderer);

    private DocumentSession Seed(int count)
    {
        var session = new DocumentSession(Guid.NewGuid(), editorCulture: _options.EditorCulture);
        for (var i = 0; i < count; i++)
            session.AddLine(101, "Gói", qty: i % 5 + 1, unitPrice: 12500m, gift: i % 2 == 1);
        return session;
    }
}

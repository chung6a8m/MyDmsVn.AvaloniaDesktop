using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed class ConnectionTests
{
    [AvaloniaFact]
    public async Task LoginUsesCanonicalProfileClearsPasswordAndKeepsEditor()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-connection-"));
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        var session = new TestSession();
        using var connection = new ConnectionViewModel(session, new TestReader());
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection);
        window.Show();
        var sample = window.Documents.OpenSample("sample-a");
        sample.Editor.Text = "đang nhập";

        PressShortcut(window, Key.D5, PhysicalKey.Digit5, "5");
        Assert.Equal("Kết nối", window.ActivePageTitle);
        var panel = window.FindControl<ConnectionView>("ConnectionHost")!;
        var password = panel.FindControl<TextBox>("PasswordInput")!;
        connection.ProfileName = "Máy thử";
        connection.Origin = "https://EXAMPLE.test:443/";
        connection.Username = "operator";
        password.Text = "synthetic password";
        panel.FindControl<Button>("LoginButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal("https://example.test", session.Profile!.Origin.GetLeftPart(UriPartial.Authority));
        Assert.Equal("operator", session.Username);
        Assert.True(session.ReceivedPassword);
        Assert.True(string.IsNullOrEmpty(password.Text));
        Assert.Contains("đăng nhập", connection.ConnectionMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synthetic password", connection.ConnectionMessage, StringComparison.Ordinal);

        password.Text = "typed then left";
        PressShortcut(window, Key.D3, PhysicalKey.Digit3, "3");
        Assert.False(panel.IsVisible);
        Assert.True(string.IsNullOrEmpty(password.Text));
        Assert.Same(sample, window.Documents.Home.ActiveDockable);
        Assert.Equal("đang nhập", sample.Editor.Text);
        Assert.False(sample.Editor.IsDisposed);

        sample.Editor.Text = "";
        window.Close();
        await window.Startup;
    }

    [AvaloniaFact]
    public async Task SearchRetainsQueryAcrossPagesAndShowsForbidden()
    {
        var session = new TestSession();
        session.Connect();
        var read = new TestReader
        {
            Response = (query, _) => query.PageNumber == 1
                ? Task.FromResult(new ReadPage<Product>([TestProduct], 1, 25, 26))
                : Task.FromException<ReadPage<Product>>(new ClientApiException(ApiFailure.Forbidden)),
        };
        using var connection = new ConnectionViewModel(session, read) { SearchText = "  cà phê  " };

        await connection.SearchCommand.ExecuteAsync(null);
        Assert.Equal(new CatalogQuery("cà phê"), read.Query);
        Assert.Equal(TestProduct, Assert.Single(connection.Products));
        Assert.True(connection.CanGoForward);
        Assert.False(connection.CanGoBack);
        Assert.Contains("Bán hàng · Được đọc", connection.ReadPermissions);
        Assert.Contains("Nhập hàng · Chưa xác nhận", connection.ReadPermissions);

        await connection.NextPageCommand.ExecuteAsync(null);
        Assert.Equal(new CatalogQuery("cà phê", PageNumber: 2), read.Query);
        Assert.Contains("không có quyền", connection.ReadMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(TestProduct, Assert.Single(connection.Products));
    }

    [AvaloniaFact]
    public async Task CancelAndLogoutFenceLateResultsAndKeepDraft()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-connection-"));
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        var session = new TestSession();
        session.Connect();
        var firstResponse = new TaskCompletionSource<ReadPage<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondResponse = new TaskCompletionSource<ReadPage<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = new TestReader
        {
            Response = (query, _) => query.Search == "cũ" ? firstResponse.Task : secondResponse.Task,
        };
        using var connection = new ConnectionViewModel(session, read);
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection);
        window.Show();
        var sample = window.Documents.OpenSample("sample-a");
        sample.Editor.Text = "nháp giữ nguyên";
        PressShortcut(window, Key.D5, PhysicalKey.Digit5, "5");

        connection.SearchText = "cũ";
        var cancelled = connection.SearchCommand.ExecuteAsync(null);
        var firstToken = read.Cancellation;
        connection.CancelReadCommand.Execute(null);
        Assert.True(firstToken.IsCancellationRequested);
        Assert.Contains("hủy", connection.ReadMessage, StringComparison.OrdinalIgnoreCase);

        connection.SearchText = "mới";
        var onLogout = connection.SearchCommand.ExecuteAsync(null);
        Assert.Equal("mới", read.Query!.Search);
        var secondToken = read.Cancellation;
        await connection.SignOutCommand.ExecuteAsync(null);
        Assert.True(secondToken.IsCancellationRequested);
        Assert.False(connection.IsConnected);

        session.Connect();
        firstResponse.SetResult(new ReadPage<Product>([TestProduct], 1, 25, 1));
        secondResponse.SetResult(new ReadPage<Product>([TestProduct], 1, 25, 1));
        await Task.WhenAll(cancelled, onLogout);
        Assert.True(connection.IsConnected);
        Assert.Empty(connection.Products);
        Assert.Empty(connection.ReadMessage);
        Assert.Empty(connection.SearchText);

        PressShortcut(window, Key.D3, PhysicalKey.Digit3, "3");
        Assert.Same(sample, window.Documents.Home.ActiveDockable);
        Assert.Equal("nháp giữ nguyên", sample.Editor.Text);
        sample.Editor.Text = "";
        window.Close();
        await window.Startup;
    }

    private static Product TestProduct { get; } = new(1, "P-01", "Cà phê", true, "kg", null);

    [AvaloniaFact]
    public void SessionFailureShowsItsCauseOnlyForTheEndedGeneration()
    {
        var session = new TestSession();
        session.Connect();
        using var connection = new ConnectionViewModel(session, new TestReader());

        session.FailWith(ApiFailure.Timeout);
        Assert.False(connection.IsConnected);
        Assert.Contains("quá thời gian", connection.ConnectionMessage, StringComparison.OrdinalIgnoreCase);

        session.Connect();
        Assert.True(connection.IsConnected);
        Assert.Equal("Đã đăng nhập.", connection.ConnectionMessage);

        session.Disconnect();
        Assert.False(connection.IsConnected);
        Assert.Equal("Phiên đăng nhập đã kết thúc.", connection.ConnectionMessage);
    }

    private static void PressShortcut(Window window, Key key, PhysicalKey position, string text)
    {
        window.KeyPress(key, RawInputModifiers.Control, position, text);
        window.KeyRelease(key, RawInputModifiers.Control, position, text);
    }

    private sealed class TestSession : ISessionClient
    {
        private long _generation;
        public SessionSnapshot? Current { get; private set; }
        public SessionFault? LastFault { get; private set; }
        public event Action? Changed;
        public ConnectionProfile? Profile { get; private set; }
        public string? Username { get; private set; }
        public bool ReceivedPassword { get; private set; }

        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password,
            CancellationToken cancellationToken)
        {
            Profile = profile;
            Username = username;
            ReceivedPassword = password == "synthetic password";
            return Task.FromException<SessionSnapshot>(new ClientApiException(ApiFailure.Unauthorized));
        }

        public Task LogoutAsync(CancellationToken cancellationToken)
        {
            LastFault = null;
            Disconnect();
            return Task.CompletedTask;
        }

        public void Connect()
        {
            Current = new SessionSnapshot(++_generation, ConnectionProfile.Create("Hồ sơ", "https://example.test"),
                new SessionIdentity(1, "operator", "Operator"),
                new Dictionary<string, SessionCapabilities> { ["sales"] = new(true, false, false) });
            Changed?.Invoke();
        }

        public void FailWith(ApiFailure failure)
        {
            LastFault = new SessionFault(_generation, failure);
            Disconnect();
        }

        public void Disconnect()
        {
            Current = null;
            Changed?.Invoke();
        }
    }

    private sealed class TestReader : IProductReader
    {
        public Func<CatalogQuery, CancellationToken, Task<ReadPage<Product>>>? Response { get; init; }
        public CatalogQuery? Query { get; private set; }
        public CancellationToken Cancellation { get; private set; }

        public Task<ReadPage<Product>> ListProductsAsync(CatalogQuery query, CancellationToken cancellationToken)
        {
            Query = query;
            Cancellation = cancellationToken;
            return (Response ?? throw new InvalidOperationException("No read expected in this test."))(query, cancellationToken);
        }
    }
}

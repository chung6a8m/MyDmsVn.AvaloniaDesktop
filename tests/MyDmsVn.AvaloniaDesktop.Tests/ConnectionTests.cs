using Microsoft.Data.Sqlite;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.Recovery;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;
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
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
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
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        window.Show();
        var sample = window.Documents.OpenSample("sample-a");
        await sample.DraftReady;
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
        Assert.Empty(sample.Editor.Text);

        session.Connect();
        await sample.DraftReady;
        firstResponse.SetResult(new ReadPage<Product>([TestProduct], 1, 25, 1));
        secondResponse.SetResult(new ReadPage<Product>([TestProduct], 1, 25, 1));
        await Task.WhenAll(cancelled, onLogout);
        Assert.True(connection.IsConnected);
        Assert.Empty(connection.Products);
        Assert.Empty(connection.ReadMessage);
        Assert.Empty(connection.SearchText);

        PressShortcut(window, Key.D3, PhysicalKey.Digit3, "3");
        Assert.Same(sample, window.Documents.Home.ActiveDockable);
        Assert.Empty(sample.Editor.Text);
        var restore = Assert.Single(sample.ContentPanel.GetVisualDescendants().OfType<Button>(), b => b.Name == "RestoreDraft");
        restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("nháp giữ nguyên", sample.Editor.Text);
        window.Close();
        await window.Startup;
    }

    [AvaloniaFact]
    public async Task NetworkFaultKeepsDraftEditableUntilLockedAndNewActorCannotOpenIt()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-connection-"));
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        var session = new TestSession();
        session.Connect();
        using var connection = new ConnectionViewModel(session, new TestReader());
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        window.Show();
        var sample = window.Documents.OpenSample("sample-a");
        await sample.DraftReady;

        session.FailWith(ApiFailure.Network);
        Assert.False(connection.IsConnected);
        Assert.True(connection.HasOfflineDraftScope);
        Dispatcher.UIThread.RunJobs();
        sample.Input.Focus();
        Assert.Same(sample.Input, window.FocusManager!.GetFocusedElement());
        window.KeyTextInput("  nội dung nhập khi mất mạng  ");
        Assert.True(sample.Input.CanUndo);
        await connection.LockLocalDraftsCommand.ExecuteAsync(null);
        Assert.False(sample.Input.CanUndo);
        Assert.False(connection.HasOfflineDraftScope);
        Assert.Empty(sample.Editor.Text);

        session.Connect(actor: 2);
        await sample.DraftReady;
        Assert.False(sample.Editor.HasSavedDraft);
        Assert.Empty(sample.Editor.Text);

        session.Connect(actor: 1);
        await sample.DraftReady;
        Assert.True(sample.Editor.HasSavedDraft);
        Assert.Empty(sample.Editor.Text);
        await sample.Editor.RestoreAsync();
        Assert.Equal("  nội dung nhập khi mất mạng  ", sample.Editor.Text);
        window.Close();
        await window.Startup;
    }

    [AvaloniaFact]
    public async Task InvalidationRetainsFailedDraftAcrossAnotherActorsTabClose()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-connection-"));
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        var session = new TestSession();
        session.Connect();
        using var connection = new ConnectionViewModel(session, new TestReader());
        var store = new FailingSaveStore(new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, store);
        window.Show();
        var sample = window.Documents.OpenSample("sample-a");
        await sample.DraftReady;
        const string raw = "  nháp chưa lưu \r\n   ";
        sample.Editor.Text = raw;
        Assert.False(await sample.Editor.SaveAsync());

        session.FailWith(ApiFailure.Unauthorized);
        Assert.Empty(sample.Editor.Text);
        Assert.True(window.NeedsCloseGuard);
        session.Connect(actor: 2);
        await sample.DraftReady;
        Assert.Empty(sample.Editor.Text);
        window.Documents.Factory.CloseDockable(sample);
        Assert.True(sample.Editor.IsDisposed);

        var reopened = window.Documents.OpenSample("sample-a");
        await reopened.DraftReady;
        Assert.Empty(reopened.Editor.Text);
        Assert.False(reopened.Editor.HasSavedDraft);
        session.Connect(actor: 1);
        await reopened.DraftReady;
        Assert.Equal(raw, reopened.Editor.Text);
        Assert.True(reopened.Editor.IsDirty);

        store.FailSave = false;
        Assert.True(await reopened.Editor.SaveAsync());
        Assert.False(window.NeedsCloseGuard);
        window.Close();
        await window.Startup;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReopeningSignedOutTabRecoversScratchPastActorDrafts(bool resumeAnotherActor)
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-scratch-"));
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        var session = new TestSession();
        session.Connect(actor: 2);
        using var connection = new ConnectionViewModel(session, new TestReader());
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection,
            new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        window.Show();

        const string firstDraft = "  nháp tài khoản A  ";
        const string secondDraft = "  nháp tài khoản B  ";
        const string scratch = "  scratch S1 \r\n ";
        var sample = window.Documents.OpenSample("sample-a");
        await sample.DraftReady;
        sample.Editor.Text = secondDraft;
        session.FailWith(ApiFailure.Unauthorized);
        session.Connect(actor: 1);
        await sample.DraftReady;
        sample.Editor.Text = firstDraft;
        session.FailWith(ApiFailure.Unauthorized);
        sample.Editor.Text = scratch;

        session.Connect(actor: 1);
        await sample.DraftReady;
        Assert.Equal(firstDraft, sample.Editor.Text);
        Assert.True(await sample.Editor.SaveAsync());
        window.Documents.Factory.CloseDockable(sample);
        Assert.True(sample.Editor.IsDisposed);
        session.Disconnect();

        var reopened = window.Documents.OpenSample("sample-a");
        await reopened.DraftReady;
        Assert.Equal(scratch, reopened.Input.Text);
        Assert.True(reopened.Editor.IsDirty);
        Assert.True(window.NeedsCloseGuard);

        string expectedScratch = scratch;
        if (resumeAnotherActor)
        {
            expectedScratch += " S2 (sửa tiếp S1) ";
            reopened.Editor.Text = expectedScratch;
            session.Connect(actor: 2);
            await reopened.DraftReady;
            Assert.Equal(secondDraft, reopened.Input.Text);
            Assert.True(await reopened.Editor.SaveAsync());

            window.Documents.Factory.CloseDockable(reopened);
            Assert.True(reopened.Editor.IsDisposed);
            session.Disconnect();
            reopened = window.Documents.OpenSample("sample-a");
            await reopened.DraftReady;
            Assert.Equal(expectedScratch, reopened.Input.Text);
            Assert.True(reopened.Editor.IsDirty);
        }
        else
        {
            // Actor B still has unsaved work in the workspace. Save it before closing.
            session.Connect(actor: 2);
            await reopened.DraftReady;
            Assert.Equal(secondDraft, reopened.Editor.Text);
            Assert.True(await reopened.Editor.SaveAsync());
            session.Disconnect();
            await reopened.DraftReady;
        }

        session.Connect(actor: 3);
        await reopened.DraftReady;
        Assert.Equal(expectedScratch, reopened.Editor.Text);
        Assert.True(await reopened.Editor.SaveAsync());
        Assert.False(window.NeedsCloseGuard);
        window.Close();
        await window.Startup;
    }

    [AvaloniaFact]
    public async Task LegacyRecoveryActionFencesOldActorAndOnlyReadsOrSettles()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-recovery-"));
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        var session = new TestSession();
        session.Connect(actor: 2);
        var origin = "https://example.test";
        var identity = new PendingOperation(origin, "web4-v1", Guid.NewGuid(), 1, Guid.NewGuid(),
            new string('a', 64), "Sales.Create", "POST", "/api/v1/sales-receipts", null);
        var journal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
        // An older client left this WEB4 record. The current store can recover it and only reserves current protocols.
        Assert.True(await journal.TryReserveAsync(identity with { Protocol = "web5-resolution-v1" }, default));
        using (var sqlite = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder.Paths.PendingOperationsDirectory, "pending-operations.sqlite3"),
            Pooling = false
        }.ToString()))
        {
            sqlite.Open();
            using var markLegacy = sqlite.CreateCommand();
            markLegacy.CommandText = "UPDATE pending_operations SET protocol = 'web4-v1'";
            Assert.Equal(1, markLegacy.ExecuteNonQuery());
        }
        var transport = new RecoveryTransport();
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        using var recovery = new RecoveryViewModel(session, coordinator);
        using var connection = new ConnectionViewModel(session, new TestReader(), recovery);
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        window.Show();
        PressShortcut(window, Key.D5, PhysicalKey.Digit5, "5");
        var panel = window.FindControl<ConnectionView>("ConnectionHost")!;
        var check = panel.FindControl<Button>("CheckRecoveryButton")!;
        var status = panel.FindControl<TextBlock>("RecoveryStatusText")!;

        var command = Assert.IsAssignableFrom<IAsyncRelayCommand>(check.Command);
        await command.ExecuteAsync(null);
        Assert.Equal(ShellText.Get("RecoveryDifferentActor"), status.Text);
        Assert.Equal(0, transport.Reads);

        session.Connect(actor: 1);
        var committing = new TaskCompletionSource<OperationEvidence?>(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.Response = committing.Task;
        var oldCheck = command.ExecuteAsync(null);
        await transport.ReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));
        session.Connect(actor: 2);
        var outcome = new OperationEvidence(identity, OperationOutcomeState.Committed, 42);
        committing.SetResult(outcome);
        await oldCheck;
        Assert.Equal(ShellText.Get("RecoveryReady"), status.Text);
        Assert.Equal(identity, await journal.ReadAsync(origin, default));

        session.Connect(actor: 1);
        await command.ExecuteAsync(null);
        Assert.Equal(string.Format(ShellText.Get("RecoveryCommittedWithResult"), 42), status.Text);
        Assert.Null(await journal.ReadAsync(origin, default));
        Assert.Equal(2, transport.Reads);
        window.Close();
        await window.Startup;
    }

    [AvaloniaTheory]
    [InlineData("Sales.Update")]
    [InlineData("Sales.Post")]
    [InlineData("Receipt.Post")]
    [InlineData("Catalog.products.Update")]
    [InlineData("Security.Role.Update")]
    public async Task ConnectionRecoveryRoutesFeatureOperationsWithoutSettlingTheJournal(string kind)
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-recovery-"));
        var session = new TestSession();
        session.Connect(actor: 1);
        const string origin = "https://example.test";
        var (protocol, method, route) = kind switch
        {
            "Sales.Update" => ("web5-resolution-v1", "PUT", "/api/v1/sales-receipts/{saleId}/draft"),
            "Sales.Post" => ("web5-resolution-v1", "POST", "/api/v1/sales-receipts/{saleId}/post"),
            "Receipt.Post" => ("web5-resolution-v1", "POST", "/api/v1/goods-receipts/{receiptId}/post"),
            "Security.Role.Update" => ("master-write-v1", "POST", "/api/v1/security/mutations"),
            _ => ("master-write-v1", "PUT", "/api/v1/catalog/products/{id}"),
        };
        var identity = new PendingOperation(origin, protocol, Guid.NewGuid(), 1, Guid.NewGuid(),
            new string('a', 64), kind, method, route, 42);
        var journal = new SqlitePendingOperationStore(folder.Paths.PendingOperationsDirectory);
        Assert.True(await journal.TryReserveAsync(identity, default));
        var transport = new RecoveryTransport
        {
            Response = Task.FromResult<OperationEvidence?>(new(identity, OperationOutcomeState.Committed, 42)),
        };
        var coordinator = new WriteRecoveryCoordinator(session, journal, transport, transport, transport);
        using var recovery = new RecoveryViewModel(session, coordinator);

        await recovery.CheckCommand.ExecuteAsync(null);

        var expected = kind switch
        {
            "Sales.Update" or "Sales.Post" => "Mở nháp tương ứng trong Bán hàng để đối soát.",
            "Receipt.Post" => ShellText.Get("RecoveryOpenReceipts"),
            "Security.Role.Update" => ShellText.Get("RecoveryOpenSecurity"),
            _ => ShellText.Get("RecoveryOpenProducts")
        };
        Assert.Equal(expected, recovery.Message);
        Assert.Equal(0, transport.Reads);
        Assert.Equal(identity, await journal.ReadAsync(origin, default));
    }

    private sealed class FailingSaveStore(ILocalDraftStore inner) : ILocalDraftStore
    {
        public bool FailSave { get; set; } = true;

        public Task<LocalDraft?> ReadAsync(DraftScope scope, string key, CancellationToken token) =>
            inner.ReadAsync(scope, key, token);

        public Task SaveAsync(LocalDraft draft, CancellationToken token) => FailSave
            ? Task.FromException(new IOException())
            : inner.SaveAsync(draft, token);

        public Task DeleteAsync(DraftScope scope, string key, CancellationToken token) =>
            inner.DeleteAsync(scope, key, token);
    }

    private sealed class RecoveryTransport : IOperationRecoveryApi, IOperationMutationApi, IOperationAdmissionPolicy
    {
        public int Reads { get; private set; }
        public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<OperationEvidence?> Response { get; set; } = Task.FromResult<OperationEvidence?>(null);

        public Task<OperationEvidence?> ReadOutcomeAsync(SessionSnapshot session, PendingOperation pending,
            CancellationToken cancellationToken)
        {
            Reads++;
            ReadStarted.TrySetResult();
            return Response;
        }

        public Task<OperationEvidence?> DispatchOnceAsync(SessionSnapshot session, PendingOperation pending,
            ReadOnlyMemory<byte> body, string? rowVersion, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Recovery must not dispatch.");

        public Task<SessionSnapshot?> AdmitAsync(SessionSnapshot session, PendingOperation pending,
            bool masterFeatureWriteGranted, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Recovery check must not admit a write.");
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

        public bool TryRunIfCurrent(SessionSnapshot expected, Action action)
        {
            if (Current is not { } current || current.Generation != expected.Generation ||
                current.Profile != expected.Profile || current.Identity.UserId != expected.Identity.UserId)
                return false;
            action();
            return true;
        }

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

        public void Connect(int actor = 1)
        {
            Current = new SessionSnapshot(++_generation, ConnectionProfile.Create("Hồ sơ", "https://example.test"),
                new SessionIdentity(actor, "operator", "Operator"),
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

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.AvaloniaDesktop.Runtime;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.AvaloniaDesktop.Workspace;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.Platform;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class CatalogPageTests
{
    [AvaloniaFact]
    public async Task SalesTabClosesToDiskReopensOfflineAndIsHiddenFromOtherActors()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-"));
        var session = new CatalogSession();
        var reads = new CatalogReads();
        var store = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var drafts = new SalesDrafts(store);
        using var lifetime = new ShellLifetime(new SafeDiagnostics(folder.Paths));
        using var connection = new ConnectionViewModel(session, reads);
        using var sales = new SalesWorkspaceViewModel(session, reads, drafts, store, new SalesDraftService(null!, null!), null!);
        using var window = new ShellWindow(lifetime, new ShellViewModel(lifetime),
            new WorkspaceLayoutStore(folder.Paths.SettingsDirectory), connection, store, sales: sales);
        window.Show();
        try
        {
            session.DisconnectSales(ApiFailure.Network);
            Assert.True(window.Documents.HasOfflineDraftScope);
            window.Documents.ShowSales();
            Assert.Equal("sales", window.Documents.Home.ActiveDockable?.Id);
            sales.NewCommand.Execute(null);
            var original = Assert.IsAssignableFrom<WorkspaceTab>(window.Documents.Home.ActiveDockable);
            var editor = Assert.IsType<SalesEditorViewModel>(original.View.DataContext);
            editor.AddLine();
            editor.Note = "Chưa gửi · giữ nguyên dấu";
            Assert.True(editor.HasChanges);
            Assert.False(editor.SubmitCommand.CanExecute(null));
            await editor.SaveDraftCommand.ExecuteAsync(null);
            Assert.False(editor.HasChanges);

            window.Documents.Factory.CloseDockable(original);
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(original, window.Documents.Home.VisibleDockables!);
            await sales.RefreshDraftsCommand.ExecuteAsync(null);
            sales.SelectedDraft = Assert.Single(sales.SavedDrafts);
            await sales.OpenDraftCommand.ExecuteAsync(null);
            var reopened = Assert.IsAssignableFrom<WorkspaceTab>(window.Documents.Home.ActiveDockable);
            Assert.NotSame(original, reopened);
            var restored = Assert.IsType<SalesEditorViewModel>(reopened.View.DataContext);
            Assert.Equal(editor.Note, restored.Note);
            Assert.Equal(editor.Lines.Single().Raw.LineId, restored.Lines.Single().Raw.LineId);
            Assert.False(restored.SubmitCommand.CanExecute(null));

            session.SwitchActor();
            Assert.DoesNotContain(reopened, window.Documents.Home.VisibleDockables!);
            await sales.RefreshDraftsCommand.ExecuteAsync(null);
            Assert.Empty(sales.SavedDrafts);
            session.ReturnToActor();
            Assert.Contains(reopened, window.Documents.Home.VisibleDockables!);
            var layout = window.Documents.Capture(null);
            Assert.Equal(new[] { "workspace", "settings" }, layout.Tabs);
        }
        finally
        {
            window.Close();
            await window.Startup;
        }
    }

    [AvaloniaFact]
    public async Task SalesPagingUsesServerCursorAndLateSearchCannotReplaceNewRows()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-page-"));
        var session = new CatalogSession();
        var store = new SqliteLocalDraftStore(folder.Paths.DraftDirectory);
        var oldPage = new TaskCompletionSource<SalesPage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queries = new List<SalesQuery>();
        var reads = new CatalogReads
        {
            ReadSales = query =>
            {
                queries.Add(query);
                if (query.Search == "old")
                    return oldPage.Task;
                if (query.Cursor == "opaque-next")
                    return Task.FromResult(new SalesPage([Summary(2)], null, query with { Cursor = "opaque-prev" }));
                return Task.FromResult(new SalesPage([Summary(1)], query with { Cursor = "opaque-next" }, null));
            }
        };
        var current = session.Current!;
        using var model = new SalesWorkspaceViewModel(session, reads, new SalesDrafts(store), store,
            new SalesDraftService(null!, null!), null!);
        model.SetScope(new(current.Profile.Origin.AbsoluteUri.TrimEnd('/'), current.Profile.Name, current.Identity.UserId),
            current.Generation);
        model.Search = "old";
        var stale = model.SearchCommand.ExecuteAsync(null);
        model.Search = "new";
        await model.SearchCommand.ExecuteAsync(null);
        oldPage.SetResult(new SalesPage([Summary(3)], null, null));
        await stale;
        Assert.Equal(1, Assert.Single(model.Sales).SaleId);
        await model.NextCommand.ExecuteAsync(null);
        Assert.Equal(new SalesQuery(Search: "new", Cursor: "opaque-next"), queries[^1]);
        Assert.Equal(2, Assert.Single(model.Sales).SaleId);
        await model.PreviousCommand.ExecuteAsync(null);
        Assert.Equal(new SalesQuery(Search: "new", Cursor: "opaque-prev"), queries[^1]);
    }

    [AvaloniaFact]
    public async Task ProductLookupCannotReturnOrStartAcrossAnEditorSessionChange()
    {
        var session = new CatalogSession();
        var original = session.Current!;
        var waiting = new TaskCompletionSource<ReadPage<Product>>(TaskCreationOptions.RunContinuationsAsynchronously);
        int requests = 0;
        var reads = new CatalogReads
        {
            ReadProducts = _ =>
            {
                requests++;
                return waiting.Task;
            },
        };
        using var editor = new SalesEditorViewModel(session, reads, null!, null!, null!,
            new(original.Profile.Origin.AbsoluteUri.TrimEnd('/'), original.Profile.Name, original.Identity.UserId),
            "sales/fenced", new(null, null, null, null, null, "", []),
            readOnly: false, isNew: true, hasExistingDraft: false, serverTotal: null);
        editor.SetOnline(original.Generation);
        var reader = (IProductReader)editor;
        var late = reader.ListProductsAsync(new CatalogQuery("tea"));
        session.SwitchActor(); // Deliberately let the editor still hold its old generation.

        var rejected = await Assert.ThrowsAsync<ClientApiException>(() =>
            reader.ListProductsAsync(new CatalogQuery("rice")));
        Assert.Equal(ApiFailure.NoSession, rejected.Failure);
        Assert.Equal(1, requests);
        waiting.SetResult(new ReadPage<Product>([new(2, "TEA", "Trà", true, "Hộp", null)], 1, 25, 1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await late);
    }

    [AvaloniaFact]
    public async Task ReloadKeepsLaterEditsAndRestoredPostedDocumentStaysReadOnly()
    {
        using var folder = new TestDirectory(Directory.CreateTempSubdirectory("mydmsvn-sales-reload-"));
        var session = new CatalogSession();
        var current = session.Current!;
        var waiting = new TaskCompletionSource<SaleDetail>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = new CatalogReads { ReadSale = _ => waiting.Task };
        var posted = new SaleDetail(1, "SA0000000001", new(2026, 12, 2), new(1, "Khách", true),
            new(1, "Kho", true), new(1, "Nhân viên", true), DocumentStatus.Posted, "server note", null,
            Version, [], 0, null, null);
        var scope = new MyDmsVn.Client.Core.Drafts.DraftScope(current.Profile.Origin.AbsoluteUri.TrimEnd('/'),
            current.Profile.Name, current.Identity.UserId);
        var drafts = new SalesDrafts(new SqliteLocalDraftStore(folder.Paths.DraftDirectory));
        var initial = SalesEdit.FromServer(posted with { Status = DocumentStatus.Draft }, System.Globalization.CultureInfo.InvariantCulture);

        using var editor = new SalesEditorViewModel(session, reads, null!, null!, drafts, scope, "sales/posted", initial,
            readOnly: false, isNew: false, hasExistingDraft: false, serverTotal: 0);
        editor.SetOnline(current.Generation);
        var reload = editor.ReloadServerAsync();
        editor.Note = "Ghi chú nhập sau khi yêu cầu đọc";
        waiting.SetResult(posted);
        await reload;
        Assert.Equal("Ghi chú nhập sau khi yêu cầu đọc", editor.Note);
        Assert.True(editor.CanEdit);

        await editor.ReloadServerAsync();
        var saved = Assert.IsType<SalesEdit>(await drafts.ReadAsync(scope, "sales/posted", default));
        using var reopened = new SalesEditorViewModel(session, reads, null!, null!, drafts, scope, "sales/posted", saved,
            readOnly: false, isNew: false, hasExistingDraft: true, serverTotal: null);
        reopened.SetOnline(current.Generation);
        Assert.Equal("server note", reopened.Note);
        Assert.True(reopened.ReadOnly);
        Assert.False(reopened.SubmitCommand.CanExecute(null));
    }

    private static SaleSummary Summary(long id) => new(id, $"SA{id:D10}", new(2026, 12, 2), 1, "Khách", 1, "Kho",
        1, "Nhân viên", DocumentStatus.Draft, 1, 10m);
}

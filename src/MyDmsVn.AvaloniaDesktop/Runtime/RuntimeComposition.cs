using Microsoft.Extensions.DependencyInjection;
using MyDmsVn.AvaloniaDesktop.Features.Catalog;
using MyDmsVn.AvaloniaDesktop.Features.Connection;
using MyDmsVn.AvaloniaDesktop.Features.Products;
using MyDmsVn.AvaloniaDesktop.Features.Recovery;
using MyDmsVn.AvaloniaDesktop.Features.Sales;
using MyDmsVn.AvaloniaDesktop.Features.GoodsReceipts;
using MyDmsVn.AvaloniaDesktop.Features.Inventory;
using MyDmsVn.AvaloniaDesktop.Features.Security;
using MyDmsVn.Client.Core.Features.GoodsReceipts;
using MyDmsVn.Client.Core.Features.Sales;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Api.Session;
using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Documents;
using MyDmsVn.Client.Core.Drafts;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.LocalStorage;
using MyDmsVn.Client.LocalStorage.Drafts;
using MyDmsVn.Client.LocalStorage.PendingOperations;
using MyDmsVn.Client.Platform;
using MyDmsVn.Client.Platform.Printing;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.AvaloniaDesktop.Features.Printing;

namespace MyDmsVn.AvaloniaDesktop.Runtime;

internal sealed class RuntimeComposition : IDisposable
{
    private readonly ServiceProvider _provider;

    public RuntimeComposition(AppPaths paths)
    {
        _provider = new ServiceCollection()
            .AddSingleton(paths)
            .AddSingleton<IWorkspaceLayoutStore>(_ => new WorkspaceLayoutStore(paths.SettingsDirectory))
            .AddSingleton(_ => new SqliteLocalDraftStore(paths.DraftDirectory))
            .AddSingleton<ILocalDraftStore>(services => services.GetRequiredService<SqliteLocalDraftStore>())
            .AddSingleton<ILocalDraftIndex>(services => services.GetRequiredService<SqliteLocalDraftStore>())
            .AddSingleton<IConditionalLocalDraftStore>(services => services.GetRequiredService<SqliteLocalDraftStore>())
            .AddSingleton(_ => new SqlitePendingOperationStore(paths.PendingOperationsDirectory))
            .AddSingleton<IPendingOperationStore>(services => services.GetRequiredService<SqlitePendingOperationStore>())
            .AddSingleton<ISalesPostDraftStore, SqliteSalesPostDraftStore>()
            .AddSingleton<SafeDiagnostics>()
            .AddSingleton<SessionClient>()
            .AddSingleton<ISessionClient>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IReadApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IProductReader>(services => services.GetRequiredService<IReadApi>())
            .AddSingleton<IWriteCapabilityProbe>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IOperationRecoveryApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IOperationMutationApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IOperationAdmissionPolicy>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<WriteRecoveryCoordinator>()
            .AddSingleton<IProductWriteApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IProductCatalog, ProductCatalog>()
            .AddSingleton<ICatalogWriteApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<ICatalogMaintenance, CatalogMaintenance>()
            .AddSingleton<ISalesWriteApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<ISalesPostApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<SalesPostService>()
            .AddSingleton<SalesDrafts>()
            .AddSingleton<SalesDraftService>()
            .AddSingleton<IDocumentDetailReader>(services => services.GetRequiredService<IReadApi>())
            .AddSingleton<PrintPreviewService>()
            .AddSingleton<IPreviewPdfRenderer, PreviewPdfRenderer>()
            .AddSingleton<PdfPreviewLauncher>()
            .AddSingleton<DocumentPreviewWorkflow>()
            .AddScoped<SalesWorkspaceViewModel>()
            .AddSingleton<IReceiptWriteApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<IReceiptDraftWriteStore, SqliteReceiptDraftWriteStore>()
            .AddSingleton<ReceiptDrafts>()
            .AddSingleton<ReceiptWriteService>()
            .AddScoped<ReceiptWorkspaceViewModel>()
            .AddScoped<ShellLifetime>()
            .AddScoped<RecoveryViewModel>()
            .AddScoped<ShellViewModel>()
            .AddScoped<ConnectionViewModel>()
            .AddScoped<ProductsViewModel>()
            .AddScoped<CatalogWorkspaceViewModel>()
            .AddScoped<InventoryViewModel>()
            .AddSingleton<ISecurityApi>(services => services.GetRequiredService<SessionClient>())
            .AddSingleton<SecurityAdministrationService>()
            .AddScoped<SecurityViewModel>()
            .AddScoped<ShellWindow>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public SafeDiagnostics Diagnostics => _provider.GetRequiredService<SafeDiagnostics>();

    public async Task ShutdownSessionsAsync()
    {
        var result = await _provider.GetRequiredService<SessionClient>().ShutdownAsync().ConfigureAwait(false);
        DiagnosticEvent? diagnostic = result switch
        {
            SessionShutdownResult.Acknowledged => DiagnosticEvent.SessionLogoutAcknowledged,
            SessionShutdownResult.Unconfirmed => DiagnosticEvent.SessionRevocationUnconfirmed,
            SessionShutdownResult.TimedOut => DiagnosticEvent.SessionRevocationTimedOut,
            _ => null,
        };
        if (diagnostic is { } eventCode)
            Diagnostics.Record(eventCode);
    }

    public ShellScope OpenShell()
    {
        var scope = _provider.CreateScope();
        try
        {
            return new ShellScope(scope, scope.ServiceProvider.GetRequiredService<ShellWindow>(),
                scope.ServiceProvider.GetRequiredService<ShellLifetime>());
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    public void Dispose() => _provider.Dispose();
}

internal sealed class ShellScope(IServiceScope scope, ShellWindow window, ShellLifetime lifetime) : IDisposable
{
    public ShellWindow Window { get; } = window;
    public ShellLifetime Lifetime { get; } = lifetime;

    public void Dispose() => scope.Dispose();
}

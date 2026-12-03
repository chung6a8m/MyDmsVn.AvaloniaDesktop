using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Features.Catalog;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Features.Recovery;

internal sealed partial class RecoveryViewModel : ObservableObject, IDisposable
{
    private readonly ISessionClient _session;
    private readonly WriteRecoveryCoordinator _coordinator;
    private CancellationTokenSource? _request;
    private long? _generation;
    private bool _disposed;

    [ObservableProperty]
    private string _message = ShellText.Get("RecoveryReady");

    public RecoveryViewModel(ISessionClient session, WriteRecoveryCoordinator coordinator)
    {
        _session = session;
        _coordinator = coordinator;
        _generation = session.Current?.Generation;
        session.Changed += OnSessionChanged;
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task CheckAsync()
    {
        if (_disposed || _request is not null || _session.Current is not { } session)
            return;
        using var request = new CancellationTokenSource();
        _request = request;
        Message = ShellText.Get("RecoveryChecking");
        try
        {
            var result = await _coordinator.CheckMatchingAsync(session,
                pending => !ProductCatalog.IsProductOperation(pending) && !CatalogOperations.IsManagedOperation(pending) &&
                    !pending.Kind.StartsWith("Security.", StringComparison.Ordinal) &&
                    pending is not { Protocol: "web5-resolution-v1", Kind: "Sales.Post" }, request.Token);
            if (IsCurrent(request, session))
                Message = result switch
                {
                    { Status: RecoveryStatus.Committed, ResultId: > 0 } =>
                        string.Format(CultureInfo.CurrentCulture, ShellText.Get("RecoveryCommittedWithResult"), result.ResultId),
                    { Status: RecoveryStatus.OutsideFeature, Kind: "Sales.Create" or "Sales.Update" or "Sales.Post" } =>
                        "Mở nháp tương ứng trong Bán hàng để đối soát.",
                    { Status: RecoveryStatus.OutsideFeature, Kind: "Receipt.Create" or "Receipt.Update" or "Receipt.Post" } =>
                        ShellText.Get("RecoveryOpenReceipts"),
                    { Status: RecoveryStatus.OutsideFeature, Kind: { } kind } when kind.StartsWith("Security.", StringComparison.Ordinal)
                        => ShellText.Get("RecoveryOpenSecurity"),
                    { Status: RecoveryStatus.OutsideFeature, Kind: { } kind } when !kind.StartsWith("Catalog.products.", StringComparison.Ordinal)
                        => ShellText.Get("RecoveryOpenCatalog"),
                    { Status: RecoveryStatus.OutsideFeature } => ShellText.Get("RecoveryOpenProducts"),
                    _ => Describe(result.Status),
                };
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent(request, session))
                Message = ShellText.Get("RecoveryUnknown");
        }
        finally
        {
            if (ReferenceEquals(_request, request))
                _request = null;
        }
    }

    private bool IsCurrent(CancellationTokenSource request, SessionSnapshot session) =>
        !_disposed && ReferenceEquals(_request, request) && _session.Current?.Generation == session.Generation;

    private static string Describe(RecoveryStatus status) => ShellText.Get(status switch
    {
        RecoveryStatus.Clear => "RecoveryClear",
        RecoveryStatus.DifferentActor => "RecoveryDifferentActor",
        RecoveryStatus.Incompatible => "RecoveryIncompatible",
        RecoveryStatus.StorageUnavailable => "RecoveryStorageUnavailable",
        RecoveryStatus.Committed => "RecoveryCommitted",
        RecoveryStatus.CertifiedNotExecuted => "RecoveryCertifiedNotExecuted",
        _ => "RecoveryUnknown",
    });

    public void Cancel()
    {
        if (_request is not { } request)
            return;
        _request = null;
        request.Cancel();
        Message = ShellText.Get("RecoveryReady");
    }

    private void OnSessionChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            UpdateSession();
        else
            Dispatcher.UIThread.Post(UpdateSession);
    }

    private void UpdateSession()
    {
        var generation = _session.Current?.Generation;
        if (_disposed || _generation == generation)
            return;
        _generation = generation;
        Cancel();
        Message = ShellText.Get("RecoveryReady");
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _session.Changed -= OnSessionChanged;
        Cancel();
    }
}

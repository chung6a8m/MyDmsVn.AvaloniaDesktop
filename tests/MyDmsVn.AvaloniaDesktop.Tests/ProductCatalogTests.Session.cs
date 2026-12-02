using Avalonia.Headless.XUnit;
using MyDmsVn.AvaloniaDesktop.Features.Products;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class ProductCatalogTests
{
    [AvaloniaFact]
    public async Task ExpiredEditorResumesOnlyForOriginalProfileAndActorWithOriginalVersion()
    {
        var session = new ProductSession();
        var catalog = new ProductCatalogStub
        {
            Submit = Task.FromResult(new ProductWriteResult(new(RecoveryStatus.AdmissionRejected), []))
        };
        using var vm = new ProductsViewModel(session, new ProductReads(), catalog);
        await OpenAsync(vm);
        vm.Name = "Tên sản phẩm chưa lưu";

        session.SetCurrent(null);
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        session.SetCurrent(ProductSession.For(2, actor: 2));
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        session.SetCurrent(ProductSession.For(3, actor: 1, profileName: "Khác"));
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
        session.SetCurrent(ProductSession.For(4, actor: 1));

        Assert.True(vm.HasUnsavedChanges);
        Assert.Equal("Tên sản phẩm chưa lưu", vm.Name);
        Assert.False(vm.SaveCommand.CanExecute(null));
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Original, Assert.Single(catalog.Intents).Original);
    }

    [AvaloniaFact]
    public async Task ExpiryDuringSubmitKeepsInputButNeverReenablesSavingTheUnknownIntent()
    {
        var session = new ProductSession();
        var response = new TaskCompletionSource<ProductWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new ProductCatalogStub
        {
            Submit = response.Task,
            Check = Task.FromResult(new RecoveryCheck(RecoveryStatus.Clear))
        };
        using var vm = new ProductsViewModel(session, new ProductReads(), catalog);
        await OpenAsync(vm);
        vm.Name = "Yêu cầu chưa có phản hồi";
        var save = vm.SaveCommand.ExecuteAsync(null);

        session.SetCurrent(null);
        response.SetResult(new(new(RecoveryStatus.PendingUnknown), []));
        await save;
        session.SetCurrent(ProductSession.For(2, actor: 1));
        await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
        await vm.CheckRecoveryCommand.ExecuteAsync(null);

        Assert.Equal("Yêu cầu chưa có phản hồi", vm.Name);
        Assert.False(vm.CanEditFields);
        Assert.False(vm.SaveCommand.CanExecute(null));
        Assert.Single(catalog.Intents);
    }

    [AvaloniaFact]
    public async Task DiscardAfterSessionExpiresRemovesOnlyTheConfirmedSnapshotsEditor()
    {
        var session = new ProductSession();
        using var vm = new ProductsViewModel(session, new ProductReads(), new ProductCatalogStub());
        await OpenAsync(vm);
        vm.Name = "Bản đang sửa của tài khoản trước";
        var originalSession = session.Current!;
        session.SetCurrent(null);
        Assert.True(vm.HasRetainedUnsavedChanges);

        session.SetCurrent(ProductSession.For(2, actor: 2));
        await OpenAsync(vm);
        vm.Name = "Bản đang sửa của tài khoản mới";
        vm.DiscardCurrentEditor(originalSession);

        Assert.False(vm.HasRetainedUnsavedChanges);
        Assert.Equal("Bản đang sửa của tài khoản mới", vm.Name);
        session.SetCurrent(ProductSession.For(3, actor: 1));
        Assert.False(vm.HasEditor);
        Assert.Empty(vm.Name);
    }

    private sealed partial class ProductSession
    {
        public void SetCurrent(SessionSnapshot? snapshot)
        {
            Current = snapshot;
            Changed?.Invoke();
        }

        public static SessionSnapshot For(long generation, int actor, string profileName = "Test") =>
            Snapshot(actor) with
            {
                Generation = generation,
                Profile = ConnectionProfile.Create(profileName, "https://example.test")
            };
    }
}

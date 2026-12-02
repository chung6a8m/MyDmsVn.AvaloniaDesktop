using Avalonia.Headless.XUnit;
using MyDmsVn.AvaloniaDesktop.Features.Products;
using MyDmsVn.Client.Core.Features.Products;
using MyDmsVn.Client.Core.Recovery;

namespace MyDmsVn.AvaloniaDesktop.Tests;

public sealed partial class ProductCatalogTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CommittedReadbackSurvivesSessionSwitchAfterJournalSettlement(bool standaloneRecovery)
    {
        var session = new ProductSession();
        var backend = new InterruptedProductWrite { PauseAfterSettlement = true };
        var reads = new ProductReads { Detail = Task.FromResult(Changed with { Id = 21 }) };
        using var vm = new ProductsViewModel(session, reads, backend.Catalog(session));

        Task original;
        if (standaloneRecovery)
        {
            var pending = backend.PrepareProductWrite(session.Current!, Guid.NewGuid(),
                new(ProductWriteAction.Create, null, "NEW", "Sản phẩm mới", "kg", true)).Identity;
            Assert.True(await backend.TryReserveAsync(pending, default));
            backend.Outcome = new(pending, OperationOutcomeState.Committed, 21);
            original = vm.CheckRecoveryCommand.ExecuteAsync(null);
        }
        else
        {
            await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
            vm.NewProductCommand.Execute(null);
            vm.Code = "NEW";
            vm.Name = "Sản phẩm mới";
            vm.Unit = "kg";
            original = vm.SaveCommand.ExecuteAsync(null);
            var pending = await backend.Dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
            backend.Outcome = new(pending, OperationOutcomeState.Committed, 21);
            backend.FirstResponse.SetResult(backend.Outcome);
        }

        await backend.Settled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.Null(backend.Pending);
            Assert.Empty(reads.DetailIds);
            int previousReads = backend.RecoveryActors.Count;
            session.SetCurrent(ProductSession.For(2, actor: 2));
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.False(vm.HasEditor);
            Assert.Null(vm.RecoveredProduct);
            session.SetCurrent(ProductSession.For(3, actor: 1, profileName: "Khác"));
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.False(vm.HasEditor);
            Assert.Null(vm.RecoveredProduct);
            Assert.Equal(previousReads, backend.RecoveryActors.Count);
            Assert.Empty(reads.DetailIds);

            session.SetCurrent(ProductSession.For(4, actor: 1));
            await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
            backend.DenyRecovery = true;
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Null(vm.RecoveredProduct);
            Assert.Empty(reads.DetailIds);
            Assert.Equal(standaloneRecovery, vm.NewProductCommand.CanExecute(null));
            Assert.False(vm.SaveCommand.CanExecute(null));

            backend.DenyRecovery = false;
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal([21], reads.DetailIds);
            Assert.False(vm.IsCreating);
            Assert.False(vm.HasUnsavedChanges);
            if (standaloneRecovery)
                Assert.Equal(21, vm.RecoveredProduct?.Id);
            else
                Assert.True(vm.HasEditor);

            int recoveryReads = backend.RecoveryActors.Count;
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal(recoveryReads, backend.RecoveryActors.Count);
            Assert.Equal([21], reads.DetailIds);
        }
        finally
        {
            backend.ResumeSettlement.TrySetResult();
            await original;
        }
        Assert.Equal(standaloneRecovery ? 0 : 1, backend.Dispatches.Count);
    }

    [AvaloniaFact]
    public async Task NewJournalEntryTakesPriorityOverUnverifiableSettledHandoff()
    {
        var session = new ProductSession();
        var backend = new InterruptedProductWrite { PauseAfterSettlement = true };
        var reads = new ProductReads { Detail = Task.FromResult(Changed with { Id = 22 }) };
        using var vm = new ProductsViewModel(session, reads, backend.Catalog(session));

        var first = backend.PrepareProductWrite(session.Current!, Guid.NewGuid(),
            new(ProductWriteAction.Create, null, "FIRST", "Sản phẩm thứ nhất", "kg", true)).Identity;
        Assert.True(await backend.TryReserveAsync(first, default));
        backend.Outcome = new(first, OperationOutcomeState.Committed, 21);
        var original = vm.CheckRecoveryCommand.ExecuteAsync(null);
        await backend.Settled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            session.SetCurrent(ProductSession.For(2, actor: 1));
            await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
            Assert.True(vm.NewProductCommand.CanExecute(null));
            // The prior result can no longer be reproduced. A newer durable entry
            // must still receive an exact recovery check under the current session.
            var newer = backend.PrepareProductWrite(session.Current!, first.DeploymentEpoch,
                new(ProductWriteAction.Create, null, "SECOND", "Sản phẩm thứ hai", "kg", true)).Identity;
            Assert.True(await backend.TryReserveAsync(newer, default));
            backend.Outcome = null;
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal(newer, backend.Pending);
            Assert.False(vm.NewProductCommand.CanExecute(null));
            vm.NewProductCommand.Execute(null);
            Assert.False(vm.HasEditor);
            Assert.Empty(backend.Dispatches);

            backend.Outcome = new(newer, OperationOutcomeState.Committed, 22);
            backend.PauseAfterSettlement = false;
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal(22, vm.RecoveredProduct?.Id);
            Assert.Equal([22], reads.DetailIds);
            Assert.Null(backend.Pending);

            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal(22, vm.RecoveredProduct?.Id);
            Assert.Equal([22], reads.DetailIds);
            Assert.True(vm.NewProductCommand.CanExecute(null));
            Assert.Empty(backend.Dispatches);
            Assert.Null(backend.Pending);

            vm.NewProductCommand.Execute(null);
            vm.Code = "FRESH";
            vm.Name = "Sản phẩm độc lập";
            vm.Unit = "kg";
            reads.Detail = Task.FromResult(Changed with { Id = 23, Code = "FRESH" });
            await vm.SaveCommand.ExecuteAsync(null);
            var fresh = Assert.Single(backend.Dispatches);
            Assert.NotEqual(first.OperationId, fresh.OperationId);
            Assert.NotEqual(newer.OperationId, fresh.OperationId);
            Assert.Null(backend.Pending);
            Assert.Equal([22, 23], reads.DetailIds);
        }
        finally
        {
            backend.ResumeSettlement.TrySetResult();
            await original;
        }
    }

    [AvaloniaFact]
    public async Task ConfirmedNonExecutionSurvivesSessionSwitchAfterJournalSettlement()
    {
        var session = new ProductSession();
        var backend = new InterruptedProductWrite { PauseAfterSettlement = true };
        var reads = new ProductReads();
        using var vm = new ProductsViewModel(session, reads, backend.Catalog(session));
        await OpenAsync(vm);
        vm.Name = "Nội dung đã gửi";
        var save = vm.SaveCommand.ExecuteAsync(null);
        var pending = await backend.Dispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));
        backend.Outcome = new(pending, OperationOutcomeState.CertifiedNotExecuted, Certificate: new(
            "7104edf2-7c79-4a77-a9af-bea059957ecb", $"rv-conflict-{pending.OperationId:D}",
            "2026-12-02T08:10:00.0000000Z", "Catalog.ConcurrencyConflict"));
        backend.FirstResponse.SetResult(backend.Outcome);
        await save;
        backend.Baseline = Changed;
        reads.Detail = Task.FromResult(Changed);
        Assert.True(vm.ShowConfirm);

        var confirm = vm.ConfirmRecoveryCommand.ExecuteAsync(null);
        await backend.Settled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            Assert.Null(backend.Pending);
            int previousReads = backend.RecoveryActors.Count;
            session.SetCurrent(ProductSession.For(2, actor: 2));
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.False(vm.HasEditor);
            Assert.False(vm.ShowConfirm);
            Assert.Equal(previousReads, backend.RecoveryActors.Count);

            session.SetCurrent(ProductSession.For(3, actor: 1));
            await vm.RefreshAvailabilityCommand.ExecuteAsync(null);
            await vm.CheckRecoveryCommand.ExecuteAsync(null);
            Assert.Equal("Nội dung đã gửi", vm.Name);
            Assert.True(vm.ShowConflictActions);
            Assert.False(vm.SaveCommand.CanExecute(null));

            await vm.LoadConflictCommand.ExecuteAsync(null);
            Assert.True(vm.BeginReeditCommand.CanExecute(null));
            vm.BeginReeditCommand.Execute(null);
            Assert.Equal(Changed.Name, vm.Name);
            Assert.Single(backend.Dispatches);
        }
        finally
        {
            backend.ResumeSettlement.TrySetResult();
            await confirm;
        }

        backend.PauseAfterSettlement = false;
        vm.Name = "Thay đổi được duyệt sau đối chiếu";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(2, backend.Dispatches.Count);
        Assert.NotEqual(pending.OperationId, backend.Dispatches[1].OperationId);
        Assert.Equal(Changed.RowVersion, backend.PreparedEdits[1].Original?.RowVersion);
    }
}

using MyDmsVn.Client.Core.Capabilities;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Tests;

public sealed class PrintPreviewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly DocumentReference Reference = new(1, "Hà Nội", true);
    private static readonly SaleDetail Sale = new(7, "PB-7", new(2026, 12, 3), Reference, Reference, Reference,
        DocumentStatus.Posted, null, null, "server-version",
        [new(100, 1, 8, "Hộp", 12.3456m, 19m, true, 0m, 2m, 24.69m, "Trà gừng", true),
         new(101, 2, 8, "Hộp", 1m, 19m, false, 19m, null, null, "Trà gừng", true)], 19m, 9m, 10m);

    [Fact]
    public async Task CapturesServerAmountsAndOrderedDuplicateProducts()
    {
        var rig = new Rig();
        var request = Assert.IsType<PrintPreviewRequest>(rig.Service.Begin(PrintDocument.Sale, 7, 1));
        var snapshot = await request.LoadAsync(Token);

        Assert.Equal(1, rig.ReadCount);
        Assert.Equal("server-version", snapshot.Version);
        Assert.Equal(19m, snapshot.TotalAmount);
        Assert.Collection(snapshot.Lines,
            row => { Assert.True(row.Gift); Assert.Equal(12.3456m, row.Quantity); Assert.Equal(0m, row.Amount); },
            row => { Assert.False(row.Gift); Assert.Equal("8", row.Code); Assert.Equal(19m, row.Amount); });
    }

    [Fact]
    public async Task ReceiptKeepsUnitCostWithNoInventedTotals()
    {
        var rig = new Rig();
        var request = Assert.IsType<PrintPreviewRequest>(rig.Service.Begin(PrintDocument.Receipt, 7, 1));
        var snapshot = await request.LoadAsync(Token);
        Assert.Equal("Phiếu nhập hàng", snapshot.DocumentKind);
        Assert.Equal("Bản nháp trên máy chủ", snapshot.Status);
        Assert.Null(snapshot.TotalAmount);
        var line = Assert.Single(snapshot.Lines);
        Assert.Equal(120.0001m, line.UnitPrice);
        Assert.Null(line.Amount);
        Assert.Null(line.Unit);
    }

    [Fact]
    public async Task ServerDenialDoesNotProduceASnapshot()
    {
        var rig = new Rig { Deny = true };
        var request = Assert.IsType<PrintPreviewRequest>(rig.Service.Begin(PrintDocument.Sale, 7, 1));
        var error = await Assert.ThrowsAsync<ClientApiException>(() => request.LoadAsync(Token));
        Assert.Equal(ApiFailure.Forbidden, error.Failure);
    }

    [Fact]
    public async Task SameGenerationCapabilityRevocationStopsTheOutput()
    {
        var rig = new Rig();
        var request = Assert.IsType<PrintPreviewRequest>(rig.Service.Begin(PrintDocument.Sale, 7, 1));
        _ = await request.LoadAsync(Token);
        rig.SetRead(false);
        Assert.False(request.TryRelease(() => throw new InvalidOperationException()));
        Assert.Null(rig.Service.Begin(PrintDocument.Sale, 7, 1));
        Assert.NotNull(rig.Service.Begin(PrintDocument.Receipt, 7, 1));
    }

    [Fact]
    public async Task LateDetailCannotEscapeTheOriginalGeneration()
    {
        var rig = new Rig();
        var pending = new TaskCompletionSource<SaleDetail>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Pending = pending.Task;
        var request = Assert.IsType<PrintPreviewRequest>(rig.Service.Begin(PrintDocument.Sale, 7, 1));
        var load = request.LoadAsync(Token);
        rig.ChangeGeneration();
        pending.SetResult(Sale);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.False(request.TryRelease(() => throw new InvalidOperationException()));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.LoadAsync(Token));
        Assert.Equal(1, rig.ReadCount);
    }

    private sealed class Rig : ISessionClient, IDocumentDetailReader
    {
        public Rig() => Service = new(this, this);
        public PrintPreviewService Service { get; }
        public int ReadCount { get; private set; }
        public bool Deny { get; init; }
        public Task<SaleDetail>? Pending { get; set; }
        public SessionSnapshot? Current { get; private set; } = new(1, ConnectionProfile.Create("Test", "https://example.test"),
            new(1, "actor", "Actor"), Grants(true));
        public SessionFault? LastFault => null;
        public event Action? Changed { add { } remove { } }
        public void SetRead(bool value) => Current = Current! with { Capabilities = Grants(value) };
        public void ChangeGeneration() => Current = Current! with { Generation = 2 };
        private static Dictionary<string, SessionCapabilities> Grants(bool sales) => new()
        {
            ["sales"] = new(sales, false, false),
            ["goods-receipts"] = new(true, false, false)
        };

        public bool TryRunIfCurrent(SessionSnapshot expected, Action commit)
        {
            if (Current?.Generation != expected.Generation)
                return false;
            commit();
            return true;
        }

        public Task<SaleDetail> GetSaleAsync(long saleId, CancellationToken cancellationToken = default)
        {
            ReadCount++;
            return Deny ? Task.FromException<SaleDetail>(new ClientApiException(ApiFailure.Forbidden))
                : Pending ?? Task.FromResult(Sale);
        }

        public Task<ReceiptDetail> GetReceiptAsync(long receiptId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ReceiptDetail(receiptId, "PN-7", new(2026, 12, 3), Reference, Reference,
                DocumentStatus.Draft, null, null, "receipt-version", [new(200, 1, 8, 5m, 120.0001m, null, true)]));

        public Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task LogoutAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}

using System.Diagnostics;
using System.Globalization;
using MyDmsVn.Client.Core.Recovery;
using MyDmsVn.Client.LocalStorage.PendingOperations;

namespace MyDmsVn.Client.Platform.Tests;

public sealed partial class PendingStoreTests
{
    [Fact]
    public async Task TwoProcessesAndActorsCompeteForOneOriginAndCrashPreservesWinner()
    {
        using var directory = new ScratchDirectory();
        using var first = StartWorker(directory.Path, 1);
        using var second = StartWorker(directory.Path, 2);
        try
        {
            Assert.Equal("ready", await WorkerLine(first));
            Assert.Equal("ready", await WorkerLine(second));
            await first.StandardInput.WriteLineAsync("reserve");
            await second.StandardInput.WriteLineAsync("reserve");
            var replies = await Task.WhenAll(WorkerLine(first), WorkerLine(second));
            var receipt = Assert.Single(replies, reply => reply?.StartsWith("reserved:", StringComparison.Ordinal) == true);
            Assert.Contains("occupied", replies);

            await KillWorker(first);
            await KillWorker(second);

            var reopened = new SqlitePendingOperationStore(directory.Path);
            var pending = Assert.IsType<PendingOperation>(await reopened.ReadAsync(Origin, Cancel));
            Assert.Equal(Guid.Parse(receipt!["reserved:".Length..]), pending.OperationId);
            Assert.False(await reopened.TryReserveAsync(Operation(3), Cancel));
        }
        finally
        {
            await KillWorker(first);
            await KillWorker(second);
        }
    }

    [Fact]
    public async Task ProcessKilledBeforeReservationLeavesNoSlot()
    {
        using var directory = new ScratchDirectory();
        using var process = StartWorker(directory.Path, 1);
        try
        {
            Assert.Equal("ready", await WorkerLine(process));
            await KillWorker(process);
            var reopened = new SqlitePendingOperationStore(directory.Path);
            Assert.Null(await reopened.ReadAsync(Origin, Cancel));
            Assert.True(await reopened.TryReserveAsync(Operation(2), Cancel));
        }
        finally
        {
            await KillWorker(process);
        }
    }

    private Task<string?> WorkerLine(Process process) =>
        process.StandardOutput.ReadLineAsync(Cancel).AsTask().WaitAsync(TimeSpan.FromSeconds(15), Cancel);

    private static Process StartWorker(string directory, int actor, string workerMode = "--pending-worker")
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(PendingStoreTests).Assembly.Location);
        start.ArgumentList.Add(workerMode);
        start.ArgumentList.Add(directory);
        start.ArgumentList.Add(actor.ToString(CultureInfo.InvariantCulture));
        return Process.Start(start) ?? throw new InvalidOperationException("Unable to start storage worker.");
    }

    private static async Task KillWorker(Process process)
    {
        if (!process.HasExited)
            process.Kill();
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
    }
}

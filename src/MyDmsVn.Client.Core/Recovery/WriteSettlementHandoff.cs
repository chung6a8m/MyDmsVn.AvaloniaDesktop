using System.Collections.Concurrent;
using MyDmsVn.Client.Core.Session;

namespace MyDmsVn.Client.Core.Recovery;

// Holds verified settlements in memory between the journal commit and the consumer
// recording its next UI state. Session generations may change during that interval.
public sealed class WriteSettlementHandoff
{
    private readonly ConcurrentDictionary<(ConnectionProfile Profile, int Actor, Guid Operation), OperationEvidence> _settled = new();

    internal void Record(SessionSnapshot session, OperationEvidence evidence) =>
        _settled.TryAdd((session.Profile, session.Identity.UserId, evidence.Identity.OperationId), evidence);

    internal IEnumerable<OperationEvidence> Find(SessionSnapshot session, Func<PendingOperation, bool> includes) =>
        _settled.Where(entry => entry.Key.Profile == session.Profile &&
            entry.Key.Actor == session.Identity.UserId && includes(entry.Value.Identity))
            .Select(entry => entry.Value);

    public void Acknowledge(SessionSnapshot session, RecoveryCheck result)
    {
        if (result.OperationId is { } operation &&
            result.Status is RecoveryStatus.Committed or RecoveryStatus.ClearedForNewIntent)
            _settled.TryRemove((session.Profile, session.Identity.UserId, operation), out _);
    }
}

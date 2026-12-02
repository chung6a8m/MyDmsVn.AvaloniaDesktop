using MyDmsVn.Client.Core.Capabilities;

namespace MyDmsVn.Client.Core.Session;

public sealed record SessionSnapshot(long Generation, ConnectionProfile Profile, SessionIdentity Identity,
    IReadOnlyDictionary<string, SessionCapabilities> Capabilities);

public sealed record SessionFault(long Generation, ApiFailure Failure);

public interface ISessionClient
{
    SessionSnapshot? Current { get; }
    SessionFault? LastFault { get; }
    event Action? Changed;

    // Serialize a synchronous commit with publishing or retiring a session generation.
    // The callback runs at most once and must not wait for work that accesses the session.
    bool TryRunIfCurrent(SessionSnapshot expected, Action commit);
    Task<SessionSnapshot> LoginAsync(ConnectionProfile profile, string username, string password, CancellationToken cancellationToken);
    Task LogoutAsync(CancellationToken cancellationToken);
}

using System.Security.Cryptography;

namespace MyDmsVn.Client.Core.Recovery;

// In-memory correlation for one submission. Only the coordinator records a durable reservation.
public sealed class WriteReservation
{
    private PendingOperation? _prepared;
    private PendingOperation? _reserved;

    public Guid? PreparedOperationId => Volatile.Read(ref _prepared)?.OperationId;
    public Guid? ReservedOperationId => Volatile.Read(ref _reserved)?.OperationId;

    internal void RecordPrepared(PendingOperation pending) => Volatile.Write(ref _prepared, pending);

    internal void RecordReserved(PendingOperation pending) => Volatile.Write(ref _reserved, pending);
}

public sealed class WriteIntent
{
    private byte[]? _body;

    public WriteIntent(string origin, string protocol, Guid deploymentEpoch, int actorUserId, string fingerprint,
        string kind, string method, string routeScope, long? targetId, ReadOnlySpan<byte> body, string? originalVersion,
        int? relatedSecurityRoleId = null)
    {
        Identity = new PendingOperation(origin, protocol, deploymentEpoch, actorUserId, Guid.NewGuid(),
            kind.StartsWith("Security.", StringComparison.Ordinal)
                ? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32))
                : fingerprint,
            kind, method, routeScope, targetId) { RelatedSecurityRoleId = relatedSecurityRoleId };
        Identity.Validate();
        if (kind == "Security.User.SetMembership" && !relatedSecurityRoleId.HasValue)
            throw new ArgumentException("Membership writes require the related role ID.", nameof(relatedSecurityRoleId));
        if (RequiresRowVersion(Identity) && !IsRowVersion(originalVersion))
            throw new ArgumentException("An existing row requires the original canonical rowversion.", nameof(originalVersion));

        // The feature supplies the contract fingerprint calculated from this submitted snapshot.
        OriginalVersion = originalVersion;
        _body = body.ToArray();
    }

    public PendingOperation Identity { get; }
    public string? OriginalVersion { get; }

    internal static bool RequiresRowVersion(PendingOperation pending) =>
        pending.TargetId.HasValue && (pending.Protocol == "web5-resolution-v1"
            || pending.Kind.StartsWith("Catalog.", StringComparison.Ordinal));

    internal static bool IsRowVersion(string? value)
    {
        Span<byte> bytes = stackalloc byte[8];
        return value is { Length: 12 } && Convert.TryFromBase64String(value, bytes, out int count)
            && count == bytes.Length && Convert.ToBase64String(bytes) == value;
    }

    // Only a newly reviewed intent may enter the coordinator again.
    internal byte[]? TakeBody() => Interlocked.Exchange(ref _body, null);
}

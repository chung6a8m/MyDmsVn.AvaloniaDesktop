using System.Globalization;
using System.Net;
using MyDmsVn.Client.Core.Features.Security;
using MyDmsVn.Client.Core.Recovery;

sealed partial class Probe
{
    private const string MembershipKind = "Security.User.SetMembership";

    private async Task DispatchMembershipConflictAsync(CancellationToken token)
    {
        Start("membership-fixture-seeds-an-unassigned-user-and-role");
        var traffic = new Traffic();
        using var client = Client(traffic);
        var actor = await LoginAsync(client, UserManager, token);
        var service = Service(client, _journal);
        Require(await _journal.ReadAsync(_origin, token) is null);
        int roleId = await CommitAsync(service, actor, new CreateSecurityRole(_tag + "-role", true), token);
        int userId = await CommitAsync(service, actor,
            new CreateSecurityUser(_tag.ToLowerInvariant(), _tag + "-user", null, true,
                Guid.NewGuid().ToString("N") + "a1$"), token);

        Start("membership-related-revision-race-persists-exact-role-before-https-dispatch");
        var api = (ISecurityApi)client;
        var user = await ReadUserAsync(api, actor, userId, token);
        var role = await ReadRoleAsync(api, actor, roleId, token);
        Require(!user.RoleIds.Contains(roleId) && !role.MemberUserIds.Contains(userId));
        int priorMutations = traffic.Mutations;
        int priorResolutions = traffic.Resolutions;
        PendingOperation? beforeSend = null;
        traffic.BeforeMutation = async ct =>
        {
            beforeSend = await _journal.ReadAsync(_origin, ct);
            Require(beforeSend is { Kind: MembershipKind } && beforeSend.TargetId == userId
                && beforeSend.RelatedSecurityRoleId == roleId && beforeSend.ActorUserId == actor.Identity.UserId);
            await WaitForMembershipFixtureAsync("role-revision-advanced",
                $"READY advance-role {userId} {roleId} {role.AssignmentRevision}", ct);
        };
        var rejected = await service.SubmitAsync(actor,
            new SetSecurityUserMembership(userId, user.AssignmentRevision, roleId, role.AssignmentRevision, true), token);
        Require(beforeSend is not null && rejected.Status == RecoveryStatus.PendingUnknown
            && rejected.OperationId == beforeSend.OperationId && rejected.SecurityIssue == SecurityIssue.RevisionConflict
            && traffic.Mutations == priorMutations + 1 && traffic.Conflicts == 1 && traffic.Resolutions == priorResolutions
            && await _journal.ReadAsync(_origin, token) == beforeSend);
        var currentUser = await ReadUserAsync(api, actor, userId, token);
        var currentRole = await ReadRoleAsync(api, actor, roleId, token);
        Require(currentUser.AssignmentRevision == user.AssignmentRevision && !currentUser.RoleIds.Contains(roleId)
            && currentRole.AssignmentRevision == role.AssignmentRevision + 1 && !currentRole.MemberUserIds.Contains(userId));
        Console.WriteLine($"MEMBERSHIP {beforeSend.OperationId:D} {beforeSend.ActorUserId} {userId} {roleId} {currentUser.AssignmentRevision} {currentRole.AssignmentRevision}");
        Pass();
    }

    private async Task RecoverMembershipConflictAsync(CancellationToken token)
    {
        Start("new-process-reads-exact-membership-certificate-and-retains-fence");
        var pending = await _journal.ReadAsync(_origin, token);
        Require(pending is { Kind: MembershipKind, TargetId: > 0, RelatedSecurityRoleId: > 0 }
            && pending.OperationId == Guid.ParseExact(Required("AD08_LIVE_EXPECTED_OPERATION"), "D")
            && pending.RelatedSecurityRoleId == int.Parse(Required("AD08_LIVE_EXPECTED_ROLE_ID"), CultureInfo.InvariantCulture));
        var traffic = new Traffic();
        using var client = Client(traffic);
        var actor = await LoginAsync(client, UserManager, token);
        var service = Service(client, _journal);
        var reviewed = await service.CheckAsync(actor, token);
        var certificate = reviewed.Certificate;
        Require(pending.ActorUserId == actor.Identity.UserId && reviewed.Status == RecoveryStatus.CertifiedNotExecuted
            && reviewed.OperationId == pending.OperationId && reviewed.Kind == MembershipKind
            && reviewed.TargetId == pending.TargetId
            && certificate is { RejectionCode: "Security.RevisionConflict" }
            && certificate.CaseId == $"security-conflict-{pending.OperationId:D}"
            && await _journal.ReadAsync(_origin, token) == pending && traffic.Mutations == 0);
        Console.WriteLine($"MEMBERSHIP_CERTIFICATE {certificate.DecisionId} {certificate.CaseId}");
        Pass();

        Start("explicit-confirmation-with-denied-related-role-baseline-preserves-pending");
        await WaitForMembershipFixtureAsync("role-read-denied", "READY deny-role-read", token);
        traffic.UserReads.Clear();
        traffic.RoleReads.Clear();
        var blocked = await service.ConfirmNotExecutedAsync(actor, reviewed, token);
        Require(blocked.Status == RecoveryStatus.PendingUnknown && traffic.UserReads.SequenceEqual([HttpStatusCode.OK])
            && traffic.RoleReads.SequenceEqual([HttpStatusCode.Forbidden])
            && await _journal.ReadAsync(_origin, token) == pending && traffic.Mutations == 0);
        Pass();

        Start("explicit-confirmation-reads-both-fresh-baselines-and-clears-without-dispatch");
        await WaitForMembershipFixtureAsync("role-read-restored", "READY restore-role-read", token);
        traffic.UserReads.Clear();
        traffic.RoleReads.Clear();
        int resolutionReads = traffic.Resolutions;
        Require(await _journal.ReadAsync(_origin, token) == pending);
        var cleared = await service.ConfirmNotExecutedAsync(actor, reviewed, token);
        Require(cleared.Status == RecoveryStatus.ClearedForNewIntent && cleared.OperationId == pending.OperationId
            && traffic.UserReads.SequenceEqual([HttpStatusCode.OK]) && traffic.RoleReads.SequenceEqual([HttpStatusCode.OK])
            && traffic.Resolutions == resolutionReads + 1
            && await _journal.ReadAsync(_origin, token) is null && traffic.Mutations == 0);
        Pass();
    }

    private async Task WaitForMembershipFixtureAsync(string signal, string ready, CancellationToken token)
    {
        string path = Path.Combine(_directory, signal);
        Require(!File.Exists(path));
        Console.WriteLine(ready);
        while (!File.Exists(path))
            await Task.Delay(100, token);
    }
}

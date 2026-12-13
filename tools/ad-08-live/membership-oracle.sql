SET NOCOUNT ON;

DECLARE @operation uniqueidentifier = TRY_CONVERT(uniqueidentifier, N'$(OperationId)');
DECLARE @decision uniqueidentifier = TRY_CONVERT(uniqueidentifier, N'$(DecisionId)');
DECLARE @actor int = TRY_CONVERT(int, N'$(ActorId)');
DECLARE @user int = TRY_CONVERT(int, N'$(UserId)');
DECLARE @role int = TRY_CONVERT(int, N'$(RoleId)');
DECLARE @userRevision bigint = TRY_CONVERT(bigint, N'$(UserRevision)');
DECLARE @roleRevision bigint = TRY_CONVERT(bigint, N'$(RoleRevision)');
DECLARE @tag nvarchar(15) = N'$(RunTag)';
DECLARE @case nvarchar(128) = N'security-conflict-' + LOWER(CONVERT(nvarchar(36), @operation));

IF @operation IS NULL OR @decision IS NULL OR ISNULL(@actor, 0) <= 0 OR ISNULL(@user, 0) <= 0
    OR ISNULL(@role, 0) <= 0 OR ISNULL(@userRevision, -1) < 0 OR ISNULL(@roleRevision, -1) < 0
    OR LEFT(@tag, 5) <> N'AD08-' OR LEN(@tag) <> 15
    THROW 50001, 'Invalid membership fixture evidence arguments.', 1;

IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE UserId = @actor AND Username = N'vps106b_ci_user')
    OR NOT EXISTS (SELECT 1 FROM dbo.Users WHERE UserId = @user AND Username = LOWER(@tag)
        AND AssignmentRevision = @userRevision)
    OR NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleId = @role AND RoleName = @tag + N'-role'
        AND AssignmentRevision = @roleRevision)
    OR EXISTS (SELECT 1 FROM dbo.UserRoles WHERE UserId = @user AND RoleId = @role)
    THROW 50002, 'Unexpected membership fixture state.', 1;

IF EXISTS (SELECT 1 FROM dbo.MasterWriteJournal WHERE OperationId = @operation
    OR (OperationKind = N'Security.User.SetMembership' AND (ResultId = @user OR RequestTargetId = @user)))
    OR (SELECT COUNT(*) FROM dbo.MasterWriteTerminalAudit
        WHERE OperationKind = N'Security.User.SetMembership' AND RequestTargetId = @user) <> 1
    OR NOT EXISTS (SELECT 1 FROM dbo.MasterWriteTerminalAudit WHERE OperationId = @operation
        AND ActorUserId = @actor AND OperationKind = N'Security.User.SetMembership' AND RequestTargetId = @user
        AND DecisionId = @decision AND CaseId = @case AND ReasonCode = N'Security.RevisionConflict'
        AND EvidenceReference = N'security-revision-v1')
    THROW 50003, 'Membership conflict did not have the expected exact terminal outcome.', 1;

SELECT 'EXACT', LOWER(CONVERT(varchar(36), @operation)), @actor, @user, @role,
    @userRevision, @roleRevision, LOWER(CONVERT(varchar(36), @decision)), @case, 0, 1, 0;

SET NOCOUNT ON;

DECLARE @tag nvarchar(15) = N'$(RunTag)';
DECLARE @expected int = $(ExpectedWrites);
IF @tag NOT LIKE N'AD08-%' OR LEN(@tag) <> 15 OR @expected NOT IN (0, 12)
    THROW 50010, 'Invalid AD-08 oracle arguments.', 1;

DECLARE @userId int = (SELECT UserId FROM dbo.Users WHERE Username = LOWER(@tag));
DECLARE @roleId int = (SELECT RoleId FROM dbo.Roles WHERE RoleName = @tag + N'-role');
DECLARE @writes table (
    OperationId uniqueidentifier NOT NULL PRIMARY KEY,
    OperationKind nvarchar(64) NOT NULL,
    ActorUserId int NOT NULL,
    RequestTargetId int NULL,
    ResultId int NOT NULL,
    AssignmentRevision bigint NULL,
    RelatedRevision bigint NULL,
    Changed bit NULL,
    AddedCount int NULL,
    ValidProofShape bit NOT NULL
);

INSERT @writes
SELECT j.OperationId, j.OperationKind, j.ActorUserId, j.RequestTargetId, j.ResultId,
    s.AssignmentRevision, s.RelatedRevision, s.Changed, s.AddedCount,
    IIF(DATALENGTH(j.PublicProof) = 32 AND DATALENGTH(s.IntentDigest) = 32
        AND j.PublicProof <> s.IntentDigest, 1, 0)
FROM dbo.MasterWriteJournal j
LEFT JOIN dbo.MasterWriteSecurityResult s ON s.OperationId = j.OperationId
WHERE (j.OperationKind LIKE N'Security.User.%' AND j.ResultId = @userId)
    OR (j.OperationKind LIKE N'Security.Role.%' AND j.ResultId = @roleId);

IF (SELECT COUNT(*) FROM @writes) <> @expected
    THROW 50011, 'Unexpected number of exact committed Security operations.', 1;

IF @expected = 12
BEGIN
    IF (SELECT COUNT(DISTINCT OperationKind) FROM @writes) <> 12
       OR EXISTS (SELECT 1 FROM @writes WHERE AssignmentRevision IS NULL OR Changed <> 1
           OR ValidProofShape <> 1 OR (OperationKind LIKE N'%.Create' AND RequestTargetId IS NOT NULL)
           OR (OperationKind NOT LIKE N'%.Create' AND ISNULL(RequestTargetId, 0) <> ResultId)
           OR (OperationKind LIKE N'%.Import' AND ISNULL(AddedCount, -1) <> 1)
           OR (OperationKind NOT LIKE N'%.Import' AND AddedCount IS NOT NULL)
           OR (OperationKind = N'Security.User.SetMembership' AND RelatedRevision IS NULL)
           OR (OperationKind <> N'Security.User.SetMembership' AND RelatedRevision IS NOT NULL))
       OR NOT EXISTS (SELECT 1 FROM dbo.Users WHERE UserId = @userId AND DisplayName = @tag + N'-user' AND IsActive = 1)
       OR NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleId = @roleId AND IsActive = 1)
       OR NOT EXISTS (SELECT 1 FROM dbo.UserRoles WHERE UserId = @userId AND RoleId = @roleId)
       OR NOT EXISTS (SELECT 1 FROM dbo.UserPermissions WHERE UserId = @userId AND PermissionKey = N'Catalog.Products.Read' AND Granted = 0)
       OR NOT EXISTS (SELECT 1 FROM dbo.UserPermissions WHERE UserId = @userId AND PermissionKey = N'Catalog.Customers.Read' AND Granted = 1)
       OR (SELECT COUNT(*) FROM dbo.RolePermissions WHERE RoleId = @roleId
            AND PermissionKey IN (N'Catalog.Products.Read', N'Catalog.Customers.Read')) <> 2
       OR (SELECT COUNT(*) FROM dbo.SecurityAuditEvents WHERE
            (TargetType = N'User' AND TargetId = @userId) OR (TargetType = N'Role' AND TargetId = @roleId)) < 12
       OR EXISTS (SELECT 1 FROM dbo.MasterWriteTerminalAudit WHERE (OperationKind LIKE N'Security.User.%' AND RequestTargetId = @userId)
            OR (OperationKind LIKE N'Security.Role.%' AND RequestTargetId = @roleId))
       OR EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName IN (@tag + N'-blocked', @tag + N'-revoked'))
        THROW 50012, 'Security SQL oracle failed.', 1;
END;

SELECT 'OUTCOME', OperationKind, CONVERT(varchar(36), OperationId), ActorUserId,
    COALESCE(CONVERT(varchar(12), RequestTargetId), '-'), ResultId, AssignmentRevision,
    COALESCE(CONVERT(varchar(20), RelatedRevision), '-'), Changed, COALESCE(CONVERT(varchar(12), AddedCount), '-')
FROM @writes
ORDER BY OperationKind;

SELECT 'COUNTS', (SELECT COUNT(*) FROM @writes),
    (SELECT COUNT(*) FROM dbo.SecurityAuditEvents WHERE (TargetType = N'User' AND TargetId = @userId)
        OR (TargetType = N'Role' AND TargetId = @roleId));

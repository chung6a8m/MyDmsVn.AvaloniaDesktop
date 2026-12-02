-- The isolated seed records have CI-* codes. Select only the AD-03 probe targets.
-- Output is already redacted by column projection. Null IDs are printed as NULL.
SET NOCOUNT ON;

SELECT CONCAT_WS('|', 'CAPTURE', CONVERT(varchar(33), SYSUTCDATETIME(), 126) + 'Z',
    CAST(SERVERPROPERTY('ProductVersion') AS varchar(32)));

WITH targets AS (
    SELECT 'customers' AS family, CustomerId AS id, Code, Name, IsActive, RowVersion,
        CASE WHEN Address IS NULL AND Phone = N'5550101' AND TaxCode = N'0123456789' THEN 1 ELSE 0 END AS fields_match
        FROM dbo.Customers WHERE Code LIKE 'AD03B-%'
    UNION ALL
    SELECT 'warehouses', WarehouseId, Code, Name, IsActive, RowVersion,
        CASE WHEN Address = N'Địa chỉ kho thử' THEN 1 ELSE 0 END
        FROM dbo.Warehouses WHERE Code LIKE 'AD03B-%'
    UNION ALL
    SELECT 'employees', e.EmployeeId, e.Code, e.Name, e.IsActive, e.RowVersion,
        CASE WHEN e.Phone IS NULL AND EXISTS (
            SELECT 1 FROM dbo.MasterWriteJournal j
            WHERE j.OperationKind = 'Catalog.employees.Create'
                AND j.ResultId = e.EmployeeId AND j.ActorUserId = e.UserId
        ) THEN 1 ELSE 0 END
        FROM dbo.Employees e WHERE e.Code LIKE 'AD03B-%'
    UNION ALL
    SELECT 'products', ProductId, Code, Name, IsActive, RowVersion,
        CASE WHEN Unit = N'box' THEN 1 ELSE 0 END
        FROM dbo.Products WHERE Code LIKE 'AD03A-%'
)
SELECT CONCAT_WS('|', 'ENTITY', family, id, Code COLLATE DATABASE_DEFAULT, Name COLLATE DATABASE_DEFAULT, CAST(IsActive AS int),
    CONVERT(varchar(18), CONVERT(binary(8), RowVersion), 1), DATALENGTH(RowVersion), fields_match)
FROM targets
ORDER BY family, id;

-- Capture every operation in these dedicated fixtures so a row for an unexpected
-- target or kind remains visible. Omit proof material and operator identifiers.
SELECT CONCAT_WS('|', 'COMMITTED', OperationKind COLLATE DATABASE_DEFAULT, CONVERT(char(36), OperationId),
    CONVERT(char(36), DeploymentEpoch), ActorUserId,
    COALESCE(CONVERT(varchar(12), RequestTargetId), 'NULL'), ResultId,
    CONVERT(varchar(33), ExpiresAtUtc, 126) + 'Z')
FROM dbo.MasterWriteJournal
ORDER BY OperationKind, ExpiresAtUtc, OperationId;

SELECT CONCAT_WS('|', 'TERMINAL', OperationKind COLLATE DATABASE_DEFAULT, CONVERT(char(36), OperationId),
    CONVERT(char(36), DeploymentEpoch), ActorUserId,
    COALESCE(CONVERT(varchar(12), RequestTargetId), 'NULL'), ReasonCode COLLATE DATABASE_DEFAULT,
    CONVERT(char(36), DecisionId), CONVERT(varchar(33), DecidedAtUtc, 126) + 'Z')
FROM dbo.MasterWriteTerminalAudit
ORDER BY OperationKind, DecidedAtUtc, OperationId;

SELECT CONCAT_WS('|', 'COUNTS',
    (SELECT COUNT(*) FROM dbo.Customers),
    (SELECT COUNT(*) FROM dbo.Warehouses),
    (SELECT COUNT(*) FROM dbo.Employees),
    (SELECT COUNT(*) FROM dbo.Products),
    (SELECT COUNT(*) FROM dbo.MasterWriteJournal),
    (SELECT COUNT(*) FROM dbo.MasterWriteTerminalAudit),
    (SELECT COUNT(*) FROM dbo.StockLedger));

SET NOCOUNT ON;
DECLARE @operation uniqueidentifier = '$(Operation)';
SELECT CONCAT('COUNTS|', (SELECT COUNT(*) FROM dbo.SalesReceipts), '|',
    (SELECT COUNT(*) FROM dbo.SalesReceiptLines), '|',
    (SELECT COUNT(*) FROM dbo.WebOperationJournal), '|', (SELECT COUNT(*) FROM dbo.StockLedger));
SELECT CONCAT('EXACT|', CONVERT(varchar(36), OperationId), '|', ActorUserId, '|',
    CONVERT(varchar(36), DeploymentEpoch), '|', LOWER(CONVERT(varchar(64), RequestFingerprint, 2)), '|',
    OperationKind, '|', Disposition, '|', ResultDocumentId)
FROM dbo.WebOperationJournal WHERE OperationId = @operation;

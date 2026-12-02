SET NOCOUNT ON;

DECLARE @tag nvarchar(16) = N'$(RunTag)';
DECLARE @lost uniqueidentifier = TRY_CONVERT(uniqueidentifier, '$(LostOperation)');
DECLARE @race uniqueidentifier = TRY_CONVERT(uniqueidentifier, '$(RaceOperation)');

SELECT CONCAT('ENV|', CONVERT(varchar(32), SERVERPROPERTY('ProductVersion')), '|',
    CONVERT(varchar(64), SERVERPROPERTY('Edition')), '|', DB_NAME());
SELECT CONCAT('COUNTS|', COUNT(*), '|',
    (SELECT COUNT(*) FROM dbo.SalesReceiptLines l JOIN dbo.SalesReceipts s ON s.SaleId = l.SaleId WHERE s.Note LIKE @tag + N' %'), '|',
    (SELECT COUNT(*) FROM dbo.WebOperationJournal j JOIN dbo.SalesReceipts s ON s.SaleId = j.ResultDocumentId
        WHERE s.Note LIKE @tag + N' %' AND j.OperationKind = 1 AND j.Disposition = 'COMMITTED'), '|',
    (SELECT COUNT(*) FROM dbo.WebOperationJournal j JOIN dbo.SalesReceipts s ON s.SaleId = j.ResultDocumentId
        WHERE s.Note LIKE @tag + N' %' AND j.OperationKind = 2 AND j.Disposition = 'COMMITTED'), '|',
    (SELECT COUNT(*) FROM dbo.StockLedger), '|', (SELECT COUNT(*) FROM dbo.StockValuationEntries))
FROM dbo.SalesReceipts WHERE Note LIKE @tag + N' %';

SELECT CONCAT('SALE|', SaleId, '|', SaleNo COLLATE DATABASE_DEFAULT, '|', Status COLLATE DATABASE_DEFAULT, '|', CONVERT(varchar(16), CAST(RowVersion AS binary(8)), 2), '|',
    DATALENGTH(RowVersion), '|', Note COLLATE DATABASE_DEFAULT, '|', CASE WHEN PostedAtUtc IS NULL THEN 1 ELSE 0 END)
FROM dbo.SalesReceipts WHERE Note LIKE @tag + N' %' ORDER BY SaleId;

SELECT CONCAT('LINE|', l.SaleId, '|', l.[LineNo], '|', l.SaleLineId, '|', l.ProductId, '|',
    l.Qty, '|', l.UnitPrice, '|', l.IsGift, '|', l.LineAmount, '|',
    CASE WHEN l.PostedUnitCost IS NULL AND l.CostAmount IS NULL THEN 1 ELSE 0 END)
FROM dbo.SalesReceiptLines l
JOIN dbo.SalesReceipts s ON s.SaleId = l.SaleId
WHERE s.Note LIKE @tag + N' %' ORDER BY l.SaleId, l.[LineNo];

SELECT CONCAT('JOURNAL|', j.OperationId, '|', j.OperationKind, '|', j.RequestTargetId, '|',
    j.ResultDocumentId, '|', j.Disposition, '|', CONVERT(varchar(64), j.RequestFingerprint, 2), '|',
    CASE WHEN DATALENGTH(j.ResultBytes) > 0 THEN 1 ELSE 0 END)
FROM dbo.WebOperationJournal j
JOIN dbo.SalesReceipts s ON s.SaleId = j.ResultDocumentId
WHERE s.Note LIKE @tag + N' %' ORDER BY j.CompletedAtUtc, j.OperationId;

SELECT CONCAT('EXACT|',
    (SELECT COUNT(*) FROM dbo.WebOperationJournal WHERE OperationId = @lost AND OperationKind = 2 AND Disposition = 'COMMITTED'), '|',
    (SELECT COUNT(*) FROM dbo.WebOperationJournal WHERE OperationId = @race));

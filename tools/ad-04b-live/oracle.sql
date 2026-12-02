SET NOCOUNT ON;

DECLARE @tag nvarchar(16) = N'$(RunTag)';
DECLARE @operation uniqueidentifier = TRY_CONVERT(uniqueidentifier, '$(PostOperation)');
DECLARE @warehouse int = TRY_CONVERT(int, '$(WarehouseId)');
DECLARE @product int = TRY_CONVERT(int, '$(ProductId)');

SELECT CONCAT('ENV|', CONVERT(varchar(32), SERVERPROPERTY('ProductVersion')), '|',
    CONVERT(varchar(64), SERVERPROPERTY('Edition')));
SELECT CONCAT('POOL|', WarehouseId, '|', ProductId, '|', Quantity, '|', InventoryValue)
FROM dbo.StockBalances WHERE WarehouseId = @warehouse AND ProductId = @product;

SELECT CONCAT('COUNT|', (SELECT COUNT(*) FROM dbo.SalesReceipts
        WHERE Note LIKE @tag + N' %' AND Status = 'Draft'), '|',
    (SELECT COUNT(*) FROM dbo.SalesReceipts WHERE Note LIKE @tag + N' %' AND Status = 'Posted'), '|',
    (SELECT COUNT(*) FROM dbo.WebOperationJournal j JOIN dbo.SalesReceipts s ON s.SaleId = j.ResultDocumentId
        WHERE s.Note LIKE @tag + N' %' AND j.OperationKind = 3 AND j.Disposition = 'COMMITTED'), '|',
    (SELECT COUNT(*) FROM dbo.StockLedger l JOIN dbo.SalesReceipts s ON s.SaleId = l.DocumentId
        WHERE s.Note LIKE @tag + N' %' AND l.DocumentType = 'SalesReceipt'), '|',
    (SELECT COUNT(*) FROM dbo.StockValuationEntries v JOIN dbo.StockLedger l ON l.LedgerId = v.LedgerId
        JOIN dbo.SalesReceipts s ON s.SaleId = l.DocumentId
        WHERE s.Note LIKE @tag + N' %' AND l.DocumentType = 'SalesReceipt'));

SELECT CONCAT('SALE|', SaleId, '|', Status COLLATE DATABASE_DEFAULT, '|',
    CONVERT(varchar(16), CAST(RowVersion AS binary(8)), 2), '|',
    CASE WHEN PostedAtUtc IS NULL THEN 'no-post-time' ELSE 'posted-time' END, '|', Note COLLATE DATABASE_DEFAULT)
FROM dbo.SalesReceipts WHERE Note LIKE @tag + N' %' ORDER BY SaleId;

SELECT CONCAT('LINE|', l.SaleId, '|', l.[LineNo], '|', l.SaleLineId, '|', l.Qty, '|', l.IsGift, '|',
    l.LineAmount, '|', COALESCE(CONVERT(varchar(32), l.PostedUnitCost), 'NULL'), '|',
    COALESCE(CONVERT(varchar(32), l.CostAmount), 'NULL'), '|',
    COALESCE(CONVERT(varchar(32), stock.QuantityChange), 'NULL'), '|',
    COALESCE(CONVERT(varchar(32), v.ValueChange), 'NULL'))
FROM dbo.SalesReceiptLines l JOIN dbo.SalesReceipts s ON s.SaleId = l.SaleId
LEFT JOIN dbo.StockLedger stock ON stock.DocumentType = 'SalesReceipt' AND stock.DocumentId = l.SaleId
    AND stock.DocumentLineId = l.SaleLineId
LEFT JOIN dbo.StockValuationEntries v ON v.LedgerId = stock.LedgerId
WHERE s.Note LIKE @tag + N' %' ORDER BY l.SaleId, l.[LineNo];

SELECT CONCAT('EXACT|', OperationId, '|', OperationKind, '|', RequestTargetId, '|', ResultDocumentId, '|',
    Disposition COLLATE DATABASE_DEFAULT, '|', CONVERT(varchar(64), RequestFingerprint, 2), '|',
    CASE WHEN DATALENGTH(ResultBytes) > 0 THEN 1 ELSE 0 END)
FROM dbo.WebOperationJournal WHERE OperationId = @operation AND OperationKind = 3;

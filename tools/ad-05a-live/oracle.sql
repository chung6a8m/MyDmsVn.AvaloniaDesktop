SET NOCOUNT ON;

DECLARE @tag nvarchar(16) = N'$(RunTag)';
DECLARE @warehouse int = TRY_CONVERT(int, '$(WarehouseId)');
DECLARE @product int = TRY_CONVERT(int, '$(ProductId)');

SELECT CONCAT('ENV|', CONVERT(varchar(32), SERVERPROPERTY('ProductVersion')), '|',
    CONVERT(varchar(64), SERVERPROPERTY('Edition')));
SELECT CONCAT('POOL|', @warehouse, '|', @product, '|',
    COALESCE((SELECT Quantity FROM dbo.StockBalances WHERE WarehouseId = @warehouse AND ProductId = @product), 0), '|',
    COALESCE((SELECT InventoryValue FROM dbo.StockBalances WHERE WarehouseId = @warehouse AND ProductId = @product), 0));

SELECT CONCAT('RECEIPT|', ReceiptId, '|', Status COLLATE DATABASE_DEFAULT, '|',
    CONVERT(varchar(16), CAST(RowVersion AS binary(8)), 2), '|',
    CASE WHEN PostedAtUtc IS NULL THEN 'no-post-time' ELSE 'posted-time' END)
FROM dbo.GoodsReceipts WHERE Note = @tag + N' receipt';

SELECT CONCAT('EXACT|', j.OperationId, '|', j.OperationKind, '|',
    COALESCE(CONVERT(varchar(20), j.RequestTargetId), 'NULL'), '|', j.ResultDocumentId, '|',
    j.Disposition COLLATE DATABASE_DEFAULT, '|', CONVERT(varchar(64), j.RequestFingerprint, 2))
FROM dbo.WebOperationJournal j JOIN dbo.GoodsReceipts r ON r.ReceiptId = j.ResultDocumentId
WHERE r.Note = @tag + N' receipt' AND j.OperationKind IN (4, 5, 6)
ORDER BY j.OperationKind, j.OperationId;

SELECT CONCAT('LINE|', l.ReceiptId, '|', l.[LineNo], '|', l.ReceiptLineId, '|', l.ProductId, '|', l.Quantity, '|', l.UnitCost)
FROM dbo.GoodsReceiptLines l JOIN dbo.GoodsReceipts r ON r.ReceiptId = l.ReceiptId
WHERE r.Note = @tag + N' receipt' ORDER BY l.ReceiptId, l.[LineNo];

SELECT CONCAT('STOCK|', l.LedgerId, '|', l.DocumentId, '|', l.DocumentLineId, '|', l.QuantityChange)
FROM dbo.StockLedger l JOIN dbo.GoodsReceipts r ON r.ReceiptId = l.DocumentId
WHERE r.Note = @tag + N' receipt' AND l.DocumentType = 'GoodsReceipt'
ORDER BY l.LedgerId;

SELECT CONCAT('VALUATION|', v.LedgerId, '|', v.ValueChange)
FROM dbo.StockValuationEntries v JOIN dbo.StockLedger l ON l.LedgerId = v.LedgerId
JOIN dbo.GoodsReceipts r ON r.ReceiptId = l.DocumentId
WHERE r.Note = @tag + N' receipt' AND l.DocumentType = 'GoodsReceipt'
ORDER BY v.LedgerId;

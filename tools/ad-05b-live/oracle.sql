SET NOCOUNT ON;

DECLARE @warehouse int = TRY_CONVERT(int, '$(WarehouseId)');
DECLARE @product int = TRY_CONVERT(int, '$(ProductId)');
IF @warehouse IS NULL OR @warehouse < 1 OR @product IS NULL OR @product < 1
    THROW 50000, 'Positive synthetic fixture IDs are required.', 1;

SELECT CONCAT('ENV|', CONVERT(varchar(32), SERVERPROPERTY('ProductVersion')), '|',
    CONVERT(varchar(64), SERVERPROPERTY('Edition')));
SELECT CONCAT('B|', b.WarehouseId, '|', w.Code COLLATE DATABASE_DEFAULT, '|', w.Name COLLATE DATABASE_DEFAULT, '|', w.IsActive, '|',
    b.ProductId, '|', p.Code COLLATE DATABASE_DEFAULT, '|', p.Name COLLATE DATABASE_DEFAULT, '|', p.IsActive, '|', b.Quantity, '|', b.InventoryValue, '|',
    CONVERT(decimal(28,8), CAST(b.InventoryValue AS decimal(18,4)) /
                           NULLIF(CAST(b.Quantity AS decimal(18,4)), 0)))
FROM dbo.StockBalances b
JOIN dbo.Warehouses w ON w.WarehouseId = b.WarehouseId
JOIN dbo.Products p ON p.ProductId = b.ProductId
WHERE b.ProductId = @product
ORDER BY w.Code, b.WarehouseId, p.Code, b.ProductId;

SELECT CONCAT('C|', l.LedgerId, '|', CONVERT(varchar(27), l.PostedAtUtc, 126), 'Z|',
    l.DocumentType COLLATE DATABASE_DEFAULT, '|', l.DocumentId, '|',
    COALESCE(g.ReceiptNo, s.SaleNo, CONCAT(l.DocumentType, '#', l.DocumentId) COLLATE Latin1_General_100_CI_AI) COLLATE DATABASE_DEFAULT, '|',
    l.QuantityChange, '|', v.ValueChange, '|', l.WarehouseId, '|', w.Code COLLATE DATABASE_DEFAULT, '|', w.Name COLLATE DATABASE_DEFAULT, '|', w.IsActive, '|',
    l.ProductId, '|', p.Code COLLATE DATABASE_DEFAULT, '|', p.Name COLLATE DATABASE_DEFAULT, '|', p.IsActive)
FROM dbo.StockLedger l
JOIN dbo.StockValuationEntries v ON v.LedgerId = l.LedgerId
JOIN dbo.Warehouses w ON w.WarehouseId = l.WarehouseId
JOIN dbo.Products p ON p.ProductId = l.ProductId
LEFT JOIN dbo.GoodsReceipts g ON l.DocumentType = 'GoodsReceipt' AND l.DocumentId = g.ReceiptId
LEFT JOIN dbo.SalesReceipts s ON l.DocumentType = 'SalesReceipt' AND l.DocumentId = s.SaleId
WHERE l.WarehouseId = @warehouse AND l.ProductId = @product
ORDER BY l.PostedAtUtc, l.LedgerId;

SET NOCOUNT ON;

IF DB_NAME() <> N'MyDmsVnVps_Ci'
    THROW 51000, 'Use the isolated MyDmsVnVps_Ci fixture only.', 1;

DECLARE @result int;
BEGIN TRANSACTION;
EXEC @result = sys.sp_getapplock @Resource = N'MyDmsVn.InventoryValuation.v1', @LockMode = 'Exclusive',
    @LockOwner = 'Transaction', @DbPrincipal = 'public', @LockTimeout = 3000;
IF @result < 0
    THROW 51000, 'Fixture could not hold the valuation gate.', 1;

DECLARE @stop datetime2(7) = DATEADD(second, 5, SYSUTCDATETIME());
WHILE NOT EXISTS (
    SELECT 1 FROM sys.dm_tran_locks
    WHERE resource_type = 'APPLICATION' AND resource_database_id = DB_ID()
        AND request_status = 'WAIT' AND request_session_id <> @@SPID
)
BEGIN
    IF SYSUTCDATETIME() >= @stop
        THROW 51000, 'Fixture did not observe a post waiting on the valuation gate.', 1;
    WAITFOR DELAY '00:00:00.100';
END;

SELECT 'GATE_WAITER';
WAITFOR DELAY '00:00:06';
ROLLBACK TRANSACTION;

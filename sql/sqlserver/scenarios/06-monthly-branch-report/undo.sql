DROP INDEX IF EXISTS ncci_transactions_reporting ON dbo.transactions;
IF EXISTS (SELECT 1 FROM sys.stats WHERE name = 'st_transactions_booked_month' AND object_id = OBJECT_ID('dbo.transactions'))
    DROP STATISTICS dbo.transactions.st_transactions_booked_month;
ALTER TABLE dbo.transactions DROP COLUMN IF EXISTS booked_month;

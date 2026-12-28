-- 10,000 single-row inserts in one transaction: what every extra index costs on the write path.
SET NOCOUNT ON;
DECLARE @i int = 1;
DECLARE @base bigint = (SELECT MAX(transaction_id) FROM dbo.transactions);
DECLARE @accounts bigint = (SELECT COUNT_BIG(*) FROM dbo.accounts);
WHILE @i <= 10000
BEGIN
    INSERT INTO dbo.transactions
        (transaction_id, account_id, booked_at, direction, amount, type_code, external_reference, description)
    VALUES
        (@base + @i, (@i * CAST(7919 AS bigint)) % @accounts + 1, DATEADD(SECOND, @i, CAST('2027-01-01' AS datetime2(3))),
         'D', 10.00, 'FAST', CONCAT('W', RIGHT(CONCAT('000000000000000', @i), 15)), 'Synthetic write cost row');
    SET @i += 1;
END;

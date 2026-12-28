-- Deterministic synthetic data. Every value is derived from the row number, so both engines hold the same rows and
-- a run is repeatable. No real person, account or bank appears here: IBANs use check digits 00, which are never valid.
-- Skew is deliberate: 10 corporate accounts own about 20% of all transactions.
INSERT INTO dbo.customers WITH (TABLOCK) (customer_id, customer_no, display_name, segment)
SELECT n, RIGHT(REPLICATE('0', 10) + CAST(n AS varchar(20)), 10), CONCAT(N'Synthetic Customer ', n),
       CASE WHEN n % 100 = 0 THEN 'CORPORATE' WHEN n % 10 = 0 THEN 'SME' ELSE 'RETAIL' END
FROM (SELECT value AS n FROM GENERATE_SERIES(CAST(1 AS bigint), CAST({{customers}} AS bigint))) AS g
GO
INSERT INTO dbo.accounts WITH (TABLOCK) (account_id, customer_id, iban, branch_code, currency, status)
SELECT n, (n - 1) % {{customers}} + 1, 'TR0099999' + RIGHT(REPLICATE('0', 17) + CAST(n AS varchar(20)), 17), ((n * 7919) % 1000003) % 200 + 1,
       CASE n % 20 WHEN 0 THEN 'USD' WHEN 1 THEN 'EUR' ELSE 'TRY' END,
       CASE WHEN n % 50 = 0 THEN 'CLOSED' ELSE 'ACTIVE' END
FROM (SELECT value AS n FROM GENERATE_SERIES(CAST(1 AS bigint), CAST({{accounts}} AS bigint))) AS g
GO
INSERT INTO dbo.transactions WITH (TABLOCK)
    (transaction_id, account_id, booked_at, direction, amount, type_code, external_reference, description)
SELECT n,
       CASE WHEN ((n * 48271) % 1000003) % 100 < 20 THEN ((n * 69621) % 1000003) % 10 + 1
            ELSE (n * 15485863) % {{accounts}} + 1 END,
       DATEADD(SECOND, (n * 63072000) / ({{transactions}} + 1), CAST('2025-01-01' AS datetime2(3))),
       CASE WHEN ((n * 39373) % 1000003) % 100 < 60 THEN 'D' ELSE 'C' END,
       CAST(((n * 16807) % 1000003) / 100.0 + 1 AS decimal(19, 2)),
       CASE ((n * 40692) % 1000003) % 5 WHEN 0 THEN 'CARD' WHEN 1 THEN 'FAST' WHEN 2 THEN 'EFT' WHEN 3 THEN 'TRANSFER' ELSE 'FEE' END,
       RIGHT(REPLICATE('0', 16) + CAST(n * 7 AS varchar(20)), 16),
       'Synthetic transaction ' + RIGHT(REPLICATE('0', 12) + CAST(n AS varchar(20)), 12) + ' generated for the performance lab'
FROM (SELECT value AS n FROM GENERATE_SERIES(CAST(1 AS bigint), CAST({{transactions}} AS bigint))) AS g
GO
INSERT INTO dbo.payment_orders WITH (TABLOCK) (order_id, account_id, status, scheduled_at, amount, note)
SELECT n, (n * 15485863) % {{accounts}} + 1,
       CASE WHEN ((n * 48271) % 1000003) % 500 = 0 THEN 'PENDING' WHEN ((n * 48271) % 1000003) % 50 = 1 THEN 'REJECTED' ELSE 'COMPLETED' END,
       DATEADD(SECOND, (n * 63072000) / ({{orders}} + 1), CAST('2025-01-01' AS datetime2(3))),
       CAST(((n * 16807) % 1000003) / 100.0 + 1 AS decimal(19, 2)),
       'Synthetic payment order ' + RIGHT(REPLICATE('0', 12) + CAST(n AS varchar(20)), 12) + ' generated for the performance lab'
FROM (SELECT value AS n FROM GENERATE_SERIES(CAST(1 AS bigint), CAST({{orders}} AS bigint))) AS g
GO
CREATE INDEX ix_accounts_customer ON dbo.accounts (customer_id)
GO
CREATE INDEX ix_transactions_account ON dbo.transactions (account_id)
GO
CREATE UNIQUE INDEX ux_transactions_reference ON dbo.transactions (external_reference)
GO
CREATE INDEX ix_payment_orders_account ON dbo.payment_orders (account_id)
GO
UPDATE STATISTICS dbo.transactions WITH FULLSCAN;
UPDATE STATISTICS dbo.accounts WITH FULLSCAN;
UPDATE STATISTICS dbo.payment_orders WITH FULLSCAN;
GO

-- Column storage and batch mode for analytics, next to the row store that keeps serving OLTP.
CREATE NONCLUSTERED COLUMNSTORE INDEX ncci_transactions_reporting
    ON dbo.transactions (account_id, booked_at, direction, amount);
GO
-- The index alone made this report about 8x SLOWER: without statistics on the month expression the optimizer expected
-- 2,000,000 groups instead of 9,600 and chose a serial sort. A virtual computed column (no storage) with the same
-- expression carries the missing statistics, and the unchanged query is matched to it.
ALTER TABLE dbo.transactions ADD booked_month AS DATEFROMPARTS(YEAR(booked_at), MONTH(booked_at), 1);
GO
CREATE STATISTICS st_transactions_booked_month ON dbo.transactions (booked_month) WITH FULLSCAN;

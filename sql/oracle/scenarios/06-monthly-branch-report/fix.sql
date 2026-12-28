-- The report text does not change: the optimizer rewrites it to read the pre-aggregated materialized view.
-- With the default QUERY_REWRITE_INTEGRITY = ENFORCED a stale view is never used, so results stay correct and the
-- query falls back to the base tables until the next refresh.
CREATE MATERIALIZED VIEW mv_monthly_branch_totals
    BUILD IMMEDIATE REFRESH COMPLETE ON DEMAND ENABLE QUERY REWRITE AS
SELECT a.branch_code, TRUNC(t.booked_at, 'MM') AS booked_month, t.direction,
       COUNT(*) AS transaction_count, SUM(t.amount) AS total_amount, COUNT(t.amount) AS amount_count
FROM transactions t
JOIN accounts a ON a.account_id = t.account_id
GROUP BY a.branch_code, TRUNC(t.booked_at, 'MM'), t.direction

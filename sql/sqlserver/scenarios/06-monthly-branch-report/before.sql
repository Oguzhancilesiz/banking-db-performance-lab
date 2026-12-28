SELECT a.branch_code, DATEFROMPARTS(YEAR(t.booked_at), MONTH(t.booked_at), 1) AS booked_month, t.direction,
       COUNT_BIG(*) AS transaction_count, SUM(t.amount) AS total_amount
FROM dbo.transactions AS t
JOIN dbo.accounts AS a ON a.account_id = t.account_id
GROUP BY a.branch_code, DATEFROMPARTS(YEAR(t.booked_at), MONTH(t.booked_at), 1), t.direction
ORDER BY a.branch_code, booked_month, t.direction

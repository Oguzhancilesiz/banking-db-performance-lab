SELECT a.branch_code, TRUNC(t.booked_at, 'MM') AS booked_month, t.direction,
       COUNT(*) AS transaction_count, SUM(t.amount) AS total_amount
FROM transactions t
JOIN accounts a ON a.account_id = t.account_id
GROUP BY a.branch_code, TRUNC(t.booked_at, 'MM'), t.direction
ORDER BY a.branch_code, booked_month, t.direction

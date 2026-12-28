SELECT type_code, direction, COUNT(*) AS transaction_count, SUM(amount) AS total_amount
FROM transactions
WHERE booked_at >= :dayStart AND booked_at < :dayStart + INTERVAL '1' DAY
GROUP BY type_code, direction
ORDER BY type_code, direction

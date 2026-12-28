SELECT type_code, direction, COUNT_BIG(*) AS transaction_count, SUM(amount) AS total_amount
FROM dbo.transactions
WHERE booked_at >= @dayStart AND booked_at < DATEADD(DAY, 1, @dayStart)
GROUP BY type_code, direction
ORDER BY type_code, direction

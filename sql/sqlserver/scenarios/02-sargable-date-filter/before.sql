SELECT type_code, direction, COUNT_BIG(*) AS transaction_count, SUM(amount) AS total_amount
FROM dbo.transactions
WHERE CONVERT(char(8), booked_at, 112) = @day
GROUP BY type_code, direction
ORDER BY type_code, direction

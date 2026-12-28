SELECT type_code, direction, COUNT(*) AS transaction_count, SUM(amount) AS total_amount
FROM transactions
WHERE TO_CHAR(booked_at, 'YYYYMMDD') = :day
GROUP BY type_code, direction
ORDER BY type_code, direction

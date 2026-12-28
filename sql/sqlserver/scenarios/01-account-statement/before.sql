SELECT transaction_id, booked_at, direction, amount, type_code
FROM dbo.transactions
WHERE account_id = @accountId AND booked_at >= @fromDate AND booked_at < @toDate
ORDER BY booked_at DESC, transaction_id DESC

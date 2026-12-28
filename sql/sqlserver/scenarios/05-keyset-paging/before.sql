SELECT transaction_id, booked_at, direction, amount, type_code
FROM dbo.transactions
WHERE account_id = @accountId
ORDER BY booked_at DESC, transaction_id DESC
OFFSET @skip ROWS FETCH NEXT 50 ROWS ONLY

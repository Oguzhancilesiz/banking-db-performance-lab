-- The first range predicate is redundant for correctness but gives the optimizer a seek boundary.
SELECT TOP (50) transaction_id, booked_at, direction, amount, type_code
FROM dbo.transactions
WHERE account_id = @accountId
  AND booked_at <= @lastBookedAt
  AND (booked_at < @lastBookedAt OR transaction_id < @lastId)
ORDER BY booked_at DESC, transaction_id DESC

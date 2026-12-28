SELECT transaction_id, account_id, booked_at, amount
FROM dbo.transactions
WHERE external_reference = @reference

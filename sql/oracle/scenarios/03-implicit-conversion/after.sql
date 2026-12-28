SELECT transaction_id, account_id, booked_at, amount
FROM transactions
WHERE external_reference = :reference

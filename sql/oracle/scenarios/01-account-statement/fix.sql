-- Oracle has no INCLUDE: the selected columns are appended to the key so the table is never visited.
CREATE INDEX ix_transactions_statement
    ON transactions (account_id, booked_at DESC, transaction_id DESC, direction, amount, type_code)

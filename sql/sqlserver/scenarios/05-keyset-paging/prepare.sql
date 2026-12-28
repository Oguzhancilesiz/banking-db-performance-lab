-- Equality column first, then the range and sort columns; INCLUDE makes it covering, so there are no key lookups.
CREATE INDEX ix_transactions_statement
    ON dbo.transactions (account_id, booked_at DESC, transaction_id DESC)
    INCLUDE (direction, amount, type_code)

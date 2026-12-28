CREATE INDEX ix_transactions_booked_at ON dbo.transactions (booked_at) INCLUDE (type_code, direction, amount)

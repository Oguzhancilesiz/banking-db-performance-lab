CREATE INDEX ix_transactions_booked_at ON transactions (booked_at, type_code, direction, amount)

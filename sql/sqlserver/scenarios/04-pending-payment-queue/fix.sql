-- Only the ~0.2% of rows that are still waiting are indexed. The query must keep the literal status = 'PENDING':
-- with a parameter the optimizer cannot prove that the filtered index covers the predicate.
CREATE INDEX ix_payment_orders_pending
    ON dbo.payment_orders (scheduled_at, order_id)
    INCLUDE (account_id, amount, status)
    WHERE status = 'PENDING'

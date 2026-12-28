-- Oracle has no filtered index, but a B-tree skips rows whose keys are all NULL. The CASE expressions are NULL for
-- finished orders, so only the pending ones are stored.
CREATE INDEX ix_payment_orders_pending ON payment_orders
    (CASE WHEN status = 'PENDING' THEN scheduled_at END,
     CASE WHEN status = 'PENDING' THEN order_id END)
/
BEGIN
    DBMS_STATS.GATHER_TABLE_STATS(USER, 'PAYMENT_ORDERS', method_opt => 'FOR ALL HIDDEN COLUMNS SIZE 1', no_invalidate => FALSE);
END;

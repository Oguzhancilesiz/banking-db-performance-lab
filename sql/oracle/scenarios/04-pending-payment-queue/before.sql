SELECT order_id, account_id, scheduled_at, amount
FROM payment_orders
WHERE status = 'PENDING' AND scheduled_at <= :dueBefore
ORDER BY scheduled_at, order_id
FETCH FIRST 100 ROWS ONLY

SELECT order_id, account_id, scheduled_at, amount
FROM payment_orders
WHERE CASE WHEN status = 'PENDING' THEN scheduled_at END <= :dueBefore
ORDER BY CASE WHEN status = 'PENDING' THEN scheduled_at END, CASE WHEN status = 'PENDING' THEN order_id END
FETCH FIRST 100 ROWS ONLY

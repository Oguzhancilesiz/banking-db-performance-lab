SELECT TOP (100) order_id, account_id, scheduled_at, amount
FROM dbo.payment_orders
WHERE status = 'PENDING' AND scheduled_at <= @dueBefore
ORDER BY scheduled_at, order_id

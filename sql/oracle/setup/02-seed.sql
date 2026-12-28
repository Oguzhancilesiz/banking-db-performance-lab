-- Deterministic synthetic data. Every value is derived from the row number, so both engines hold the same rows and
-- a run is repeatable. No real person, account or bank appears here: IBANs use check digits 00, which are never valid.
-- Skew is deliberate: 10 corporate accounts own about 20% of all transactions.
INSERT /*+ APPEND */ INTO customers (customer_id, customer_no, display_name, segment)
SELECT n, LPAD(TO_CHAR(n), 10, '0'), TO_NCHAR('Synthetic Customer ' || n),
       CASE WHEN MOD(n, 100) = 0 THEN 'CORPORATE' WHEN MOD(n, 10) = 0 THEN 'SME' ELSE 'RETAIL' END
FROM (SELECT (a.x - 1) * 1000 + b.x AS n
      FROM (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= CEIL({{customers}} / 1000)) a
      CROSS JOIN (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= 1000) b)
WHERE n <= {{customers}}
/
COMMIT
/
INSERT /*+ APPEND */ INTO accounts (account_id, customer_id, iban, branch_code, currency, status)
SELECT n, MOD(n - 1, {{customers}}) + 1, 'TR0099999' || LPAD(TO_CHAR(n), 17, '0'), MOD(MOD(n * 7919, 1000003), 200) + 1,
       CASE MOD(n, 20) WHEN 0 THEN 'USD' WHEN 1 THEN 'EUR' ELSE 'TRY' END,
       CASE WHEN MOD(n, 50) = 0 THEN 'CLOSED' ELSE 'ACTIVE' END
FROM (SELECT (a.x - 1) * 1000 + b.x AS n
      FROM (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= CEIL({{accounts}} / 1000)) a
      CROSS JOIN (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= 1000) b)
WHERE n <= {{accounts}}
/
COMMIT
/
INSERT /*+ APPEND */ INTO transactions
    (transaction_id, account_id, booked_at, direction, amount, type_code, external_reference, description)
SELECT n,
       CASE WHEN MOD(MOD(n * 48271, 1000003), 100) < 20 THEN MOD(MOD(n * 69621, 1000003), 10) + 1
            ELSE MOD(n * 15485863, {{accounts}}) + 1 END,
       TIMESTAMP '2025-01-01 00:00:00' + NUMTODSINTERVAL(TRUNC(n * 63072000 / ({{transactions}} + 1)), 'SECOND'),
       CASE WHEN MOD(MOD(n * 39373, 1000003), 100) < 60 THEN 'D' ELSE 'C' END,
       MOD(n * 16807, 1000003) / 100 + 1,
       CASE MOD(MOD(n * 40692, 1000003), 5) WHEN 0 THEN 'CARD' WHEN 1 THEN 'FAST' WHEN 2 THEN 'EFT' WHEN 3 THEN 'TRANSFER' ELSE 'FEE' END,
       LPAD(TO_CHAR(n * 7), 16, '0'),
       'Synthetic transaction ' || LPAD(TO_CHAR(n), 12, '0') || ' generated for the performance lab'
FROM (SELECT (a.x - 1) * 1000 + b.x AS n
      FROM (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= CEIL({{transactions}} / 1000)) a
      CROSS JOIN (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= 1000) b)
WHERE n <= {{transactions}}
/
COMMIT
/
INSERT /*+ APPEND */ INTO payment_orders (order_id, account_id, status, scheduled_at, amount, note)
SELECT n, MOD(n * 15485863, {{accounts}}) + 1,
       CASE WHEN MOD(MOD(n * 48271, 1000003), 500) = 0 THEN 'PENDING' WHEN MOD(MOD(n * 48271, 1000003), 50) = 1 THEN 'REJECTED' ELSE 'COMPLETED' END,
       TIMESTAMP '2025-01-01 00:00:00' + NUMTODSINTERVAL(TRUNC(n * 63072000 / ({{orders}} + 1)), 'SECOND'),
       MOD(n * 16807, 1000003) / 100 + 1,
       'Synthetic payment order ' || LPAD(TO_CHAR(n), 12, '0') || ' generated for the performance lab'
FROM (SELECT (a.x - 1) * 1000 + b.x AS n
      FROM (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= CEIL({{orders}} / 1000)) a
      CROSS JOIN (SELECT LEVEL AS x FROM dual CONNECT BY LEVEL <= 1000) b)
WHERE n <= {{orders}}
/
COMMIT
/
CREATE INDEX ix_accounts_customer ON accounts (customer_id)
/
CREATE INDEX ix_transactions_account ON transactions (account_id)
/
CREATE UNIQUE INDEX ux_transactions_reference ON transactions (external_reference)
/
CREATE INDEX ix_payment_orders_account ON payment_orders (account_id)
/
BEGIN
    DBMS_STATS.GATHER_SCHEMA_STATS(USER, method_opt => 'FOR ALL COLUMNS SIZE SKEWONLY');
END;
/

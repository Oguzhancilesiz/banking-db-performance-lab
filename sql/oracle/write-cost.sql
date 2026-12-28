-- 10,000 single-row inserts in one transaction: what every extra index costs on the write path.
DECLARE
    v_base     NUMBER;
    v_accounts NUMBER;
BEGIN
    SELECT MAX(transaction_id) INTO v_base FROM transactions;
    SELECT COUNT(*) INTO v_accounts FROM accounts;
    FOR i IN 1 .. 10000 LOOP
        INSERT INTO transactions
            (transaction_id, account_id, booked_at, direction, amount, type_code, external_reference, description)
        VALUES
            (v_base + i, MOD(i * 7919, v_accounts) + 1, TIMESTAMP '2027-01-01 00:00:00' + NUMTODSINTERVAL(i, 'SECOND'),
             'D', 10, 'FAST', 'W' || LPAD(TO_CHAR(i), 15, '0'), 'Synthetic write cost row');
    END LOOP;
END;

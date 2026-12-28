-- Baseline schema: primary keys, foreign keys and (in 02-seed.sql) the single-column indexes a typical system
-- starts with. Re-running it drops and recreates the four lab tables.
DROP TABLE IF EXISTS transactions CASCADE CONSTRAINTS PURGE
/
DROP TABLE IF EXISTS payment_orders CASCADE CONSTRAINTS PURGE
/
DROP TABLE IF EXISTS accounts CASCADE CONSTRAINTS PURGE
/
DROP TABLE IF EXISTS customers CASCADE CONSTRAINTS PURGE
/
CREATE TABLE customers
(
    customer_id        NUMBER(19)         NOT NULL CONSTRAINT pk_customers PRIMARY KEY,
    customer_no        VARCHAR2(10 CHAR)  NOT NULL CONSTRAINT uq_customers_no UNIQUE,
    display_name       NVARCHAR2(60)      NOT NULL,
    segment            VARCHAR2(10 CHAR)  NOT NULL CONSTRAINT ck_customers_segment CHECK (segment IN ('RETAIL', 'SME', 'CORPORATE'))
)
/
CREATE TABLE accounts
(
    account_id         NUMBER(19)         NOT NULL CONSTRAINT pk_accounts PRIMARY KEY,
    customer_id        NUMBER(19)         NOT NULL CONSTRAINT fk_accounts_customer REFERENCES customers (customer_id),
    iban               CHAR(26 CHAR)      NOT NULL CONSTRAINT uq_accounts_iban UNIQUE,
    branch_code        NUMBER(4)          NOT NULL,
    currency           CHAR(3 CHAR)       NOT NULL,
    status             VARCHAR2(10 CHAR)  NOT NULL CONSTRAINT ck_accounts_status CHECK (status IN ('ACTIVE', 'CLOSED'))
)
/
CREATE TABLE transactions
(
    transaction_id     NUMBER(19)         NOT NULL CONSTRAINT pk_transactions PRIMARY KEY,
    account_id         NUMBER(19)         NOT NULL CONSTRAINT fk_transactions_account REFERENCES accounts (account_id),
    booked_at          TIMESTAMP(3)       NOT NULL,
    direction          CHAR(1 CHAR)       NOT NULL CONSTRAINT ck_transactions_direction CHECK (direction IN ('D', 'C')),
    amount             NUMBER(19, 2)      NOT NULL CONSTRAINT ck_transactions_amount CHECK (amount > 0),
    type_code          VARCHAR2(10 CHAR)  NOT NULL,
    external_reference VARCHAR2(16 CHAR)  NOT NULL,
    description        VARCHAR2(140 CHAR) NOT NULL
)
/
CREATE TABLE payment_orders
(
    order_id           NUMBER(19)         NOT NULL CONSTRAINT pk_payment_orders PRIMARY KEY,
    account_id         NUMBER(19)         NOT NULL CONSTRAINT fk_payment_orders_account REFERENCES accounts (account_id),
    status             VARCHAR2(10 CHAR)  NOT NULL CONSTRAINT ck_payment_orders_status CHECK (status IN ('PENDING', 'COMPLETED', 'REJECTED')),
    scheduled_at       TIMESTAMP(3)       NOT NULL,
    amount             NUMBER(19, 2)      NOT NULL CONSTRAINT ck_payment_orders_amount CHECK (amount > 0),
    note               VARCHAR2(140 CHAR) NOT NULL
)
/

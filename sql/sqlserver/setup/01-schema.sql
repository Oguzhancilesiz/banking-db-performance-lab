-- Baseline schema: primary keys, foreign keys and (in 02-seed.sql) the single-column indexes a typical system
-- starts with. Re-running it drops and recreates the four lab tables.
DROP TABLE IF EXISTS dbo.transactions
GO
DROP TABLE IF EXISTS dbo.payment_orders
GO
DROP TABLE IF EXISTS dbo.accounts
GO
DROP TABLE IF EXISTS dbo.customers
GO
CREATE TABLE dbo.customers
(
    customer_id        bigint             NOT NULL CONSTRAINT pk_customers PRIMARY KEY,
    customer_no        varchar(10)        NOT NULL CONSTRAINT uq_customers_no UNIQUE,
    display_name       nvarchar(60)       NOT NULL,
    segment            varchar(10)        NOT NULL CONSTRAINT ck_customers_segment CHECK (segment IN ('RETAIL', 'SME', 'CORPORATE'))
)
GO
CREATE TABLE dbo.accounts
(
    account_id         bigint             NOT NULL CONSTRAINT pk_accounts PRIMARY KEY,
    customer_id        bigint             NOT NULL CONSTRAINT fk_accounts_customer REFERENCES dbo.customers (customer_id),
    iban               char(26)           NOT NULL CONSTRAINT uq_accounts_iban UNIQUE,
    branch_code        smallint           NOT NULL,
    currency           char(3)            NOT NULL,
    status             varchar(10)        NOT NULL CONSTRAINT ck_accounts_status CHECK (status IN ('ACTIVE', 'CLOSED'))
)
GO
CREATE TABLE dbo.transactions
(
    transaction_id     bigint             NOT NULL CONSTRAINT pk_transactions PRIMARY KEY,
    account_id         bigint             NOT NULL CONSTRAINT fk_transactions_account REFERENCES dbo.accounts (account_id),
    booked_at          datetime2(3)       NOT NULL,
    direction          char(1)            NOT NULL CONSTRAINT ck_transactions_direction CHECK (direction IN ('D', 'C')),
    amount             decimal(19, 2)     NOT NULL CONSTRAINT ck_transactions_amount CHECK (amount > 0),
    type_code          varchar(10)        NOT NULL,
    external_reference varchar(16)        NOT NULL,
    description        varchar(140)       NOT NULL
)
GO
CREATE TABLE dbo.payment_orders
(
    order_id           bigint             NOT NULL CONSTRAINT pk_payment_orders PRIMARY KEY,
    account_id         bigint             NOT NULL CONSTRAINT fk_payment_orders_account REFERENCES dbo.accounts (account_id),
    status             varchar(10)        NOT NULL CONSTRAINT ck_payment_orders_status CHECK (status IN ('PENDING', 'COMPLETED', 'REJECTED')),
    scheduled_at       datetime2(3)       NOT NULL,
    amount             decimal(19, 2)     NOT NULL CONSTRAINT ck_payment_orders_amount CHECK (amount > 0),
    note               varchar(140)       NOT NULL
)
GO

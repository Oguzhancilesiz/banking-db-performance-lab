-- The API signs in with its own login that can only read the two tables it needs.
IF SUSER_ID('statement_api') IS NULL
    CREATE LOGIN statement_api WITH PASSWORD = '{{appPassword}}';
ELSE
    ALTER LOGIN statement_api WITH PASSWORD = '{{appPassword}}';
IF USER_ID('statement_api') IS NULL
    CREATE USER statement_api FOR LOGIN statement_api;
GRANT SELECT ON dbo.accounts TO statement_api;
GRANT SELECT ON dbo.transactions TO statement_api;

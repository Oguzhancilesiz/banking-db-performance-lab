# Source this file to run dblab and the integration tests from the host:  . scripts/env.sh
set -a
. ./.env
DBLAB_SQLSERVER="Server=127.0.0.1,14333;Database=BankLab;User Id=sa;Password=${MSSQL_SA_PASSWORD};TrustServerCertificate=True"
DBLAB_ORACLE="Data Source=127.0.0.1:15210/FREEPDB1;User Id=lab;Password=${LAB_DB_PASSWORD}"
DBLAB_API_SQLSERVER="Server=127.0.0.1,14333;Database=BankLab;User Id=statement_api;Password=${LAB_DB_PASSWORD};TrustServerCertificate=True"
DBLAB_APP_PASSWORD="${LAB_DB_PASSWORD}"
set +a

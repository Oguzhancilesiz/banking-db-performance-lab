-- Runs once as SYS when the Oracle container is first started.
-- LAB owns the schema and may read the statistics that the benchmark reports. It is a lab user, not a model for
-- production grants.
ALTER SESSION SET CONTAINER = FREEPDB1;
GRANT CREATE MATERIALIZED VIEW TO lab;
GRANT SELECT ON v_$mystat TO lab;
GRANT SELECT ON v_$statname TO lab;
GRANT SELECT ON v_$session TO lab;
GRANT SELECT ON v_$sql TO lab;
GRANT SELECT ON v_$sql_plan TO lab;
GRANT SELECT ON v_$sql_plan_statistics_all TO lab;

using System.Xml.Linq;
using DbLab.Bench;
using DbLab.Bench.Engines;

namespace DbLab.Tests;

public class BenchTests
{
    [Fact]
    public void SplitBatches_splits_only_on_separator_lines()
    {
        Assert.Equal(["SELECT 1", "SELECT 'GO home'"], SqlScript.SplitBatches("SELECT 1\r\ngo\r\nSELECT 'GO home'\nGO\n", "GO"));
        Assert.Equal(["SELECT 4 / 2 FROM dual", "BEGIN\n  NULL;\nEND;"], SqlScript.SplitBatches("SELECT 4 / 2 FROM dual\n/\nBEGIN\n  NULL;\nEND;\n/\n", "/"));
    }

    [Fact]
    public void Render_replaces_known_tokens_and_rejects_unknown_ones()
    {
        var values = new Dictionary<string, string> { ["rows"] = "10" };
        Assert.Equal("TOP 10", SqlScript.Render("TOP {{rows}}", values));
        Assert.Throws<InvalidOperationException>(() => SqlScript.Render("{{typo}}", values));
    }

    [Fact]
    public void ParseLogicalReads_adds_tables_and_lob_reads_but_not_physical_reads()
    {
        const string message = """
            Table 'transactions'. Scan count 1, logical reads 120, physical reads 7, page server reads 0, read-ahead reads 9, lob logical reads 30, lob physical reads 5, lob page server reads 0.
            Table 'accounts'. Scan count 1, logical reads 4, physical reads 0, lob logical reads 0.
            """;
        Assert.Equal(154, SqlServerEngine.ParseLogicalReads(message));
    }

    [Fact]
    public void SqlServer_summary_names_seeks_and_key_lookups()
    {
        var plan = XDocument.Parse("""
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan">
              <RelOp PhysicalOp="Nested Loops"><NestedLoops>
                <RelOp PhysicalOp="Index Seek"><IndexScan><Object Table="[t]" Index="[ix_a]" /></IndexScan></RelOp>
                <RelOp PhysicalOp="Clustered Index Seek"><IndexScan Lookup="1"><Object Table="[t]" Index="[pk_t]" /></IndexScan></RelOp>
              </NestedLoops></RelOp>
            </ShowPlanXML>
            """);
        Assert.Equal("Index Seek (ix_a) + Key Lookup (pk_t)", SqlServerEngine.Summarize(plan));
    }

    [Fact]
    public void Oracle_summary_keeps_only_data_access_lines()
    {
        string[] lines =
        [
            "| Id  | Operation                   | Name   | Starts |",
            "|   0 | SELECT STATEMENT            |        |      1 |",
            "|*  1 |  TABLE ACCESS BY INDEX ROWID| T      |      1 |",
            "|*  2 |   INDEX RANGE SCAN          | IX_A   |      1 |",
        ];
        Assert.Equal("TABLE ACCESS BY INDEX ROWID (T) + INDEX RANGE SCAN (IX_A)", OracleEngine.Summarize(lines));
    }

    [Fact]
    public void Fingerprint_is_engine_neutral_and_sensitive_to_order()
    {
        // SQL Server returns bigint and decimal(19,2); Oracle returns decimal for both and pads CHAR columns.
        object[] fromSqlServer = [5L, 10.50m, "D", new DateTime(2026, 1, 2)];
        object[] fromOracle = [5m, 10.5m, "D ", new DateTime(2026, 1, 2)];
        object[] other = [6L, 1m, "C", new DateTime(2026, 1, 2)];

        Assert.Equal(ResultFingerprint.Compute([fromSqlServer]), ResultFingerprint.Compute([fromOracle]));
        Assert.NotEqual(ResultFingerprint.Compute([fromSqlServer, other]), ResultFingerprint.Compute([other, fromSqlServer]));
    }

    [Theory]
    [InlineData(new[] { 3d, 1d, 2d }, 2d)]
    [InlineData(new[] { 4d, 1d, 2d, 3d }, 2.5d)]
    public void Median_handles_odd_and_even_counts(double[] values, double expected) =>
        Assert.Equal(expected, BenchmarkRunner.Median(values));

    [Theory]
    [InlineData("sqlserver")]
    [InlineData("oracle")]
    public void Every_scenario_has_its_queries_and_an_undo_for_each_change(string engine)
    {
        var catalog = ScenarioCatalog.Default;
        var scenarios = catalog.Load();
        Assert.Equal(6, scenarios.Count);
        Assert.All(scenarios, scenario =>
        {
            Assert.NotEmpty(catalog.Query(engine, scenario, "before.sql"));
            Assert.NotEmpty(catalog.Query(engine, scenario, "after.sql"));
            Assert.True(scenario.Technique.ContainsKey(engine));
            var changesSchema = catalog.Optional(engine, scenario, "prepare.sql") ?? catalog.Optional(engine, scenario, "fix.sql");
            Assert.Equal(changesSchema is null, catalog.Optional(engine, scenario, "undo.sql") is null);
        });
    }
}

using System.Net.Http.Json;
using DbLab.Bench;
using DbLab.Bench.Engines;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Statement.Api;

namespace DbLab.IntegrationTests;

/// <summary>
/// Run against a database that `dblab setup` has filled. They assert logical reads and result equality, never
/// milliseconds, so they are stable on slow CI machines. Without a connection string they are skipped, unless
/// DBLAB_REQUIRE_DATABASES lists the engine, which CI does so that a broken setup cannot pass as "skipped".
/// </summary>
public class DatabaseTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Scenarios()
    {
        var data = new TheoryData<string, string>();
        foreach (var engine in new[] { "sqlserver", "oracle" })
        {
            foreach (var scenario in ScenarioCatalog.Default.Load())
            {
                data.Add(engine, scenario.Id);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Tuned_query_returns_the_same_rows_with_far_fewer_reads(string engineName, string scenarioId)
    {
        await using var engine = Connect(engineName);
        await engine.OpenAsync(Token);
        var rows = Convert.ToInt32(await engine.ScalarAsync("SELECT COUNT(*) FROM transactions", Token), System.Globalization.CultureInfo.InvariantCulture);
        var runner = new BenchmarkRunner(engine, ScenarioCatalog.Default, new DataScale(rows), iterations: 1);
        var scenario = ScenarioCatalog.Default.Load().Single(s => s.Id == scenarioId);

        var result = await runner.RunScenarioAsync(scenario, Token);

        Assert.True(result.Before.Rows > 0, "The scenario must return rows, otherwise equality proves nothing.");
        Assert.Equal(result.Before.Fingerprint, result.After.Fingerprint);
        Assert.True(result.ReadReduction >= 3, $"Reads went from {result.Before.LogicalReads} to {result.After.LogicalReads}.");
    }

    [Fact]
    public async Task Api_pages_through_a_real_statement_with_its_read_only_login()
    {
        await using var engine = Connect("sqlserver");
        await engine.OpenAsync(Token);
        var connectionString = Environment.GetEnvironmentVariable("DBLAB_API_SQLSERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(connectionString), "DBLAB_API_SQLSERVER is not set.");
        var expected = Convert.ToInt32(await engine.ScalarAsync(
            "SELECT COUNT(*) FROM transactions WHERE account_id = 1 AND booked_at >= '20260301' AND booked_at < '20260308'", Token), System.Globalization.CultureInfo.InvariantCulture);

        await using var factory = new WebApplicationFactory<DatabaseHealthCheck>()
            .WithWebHostBuilder(host => host.UseSetting("ConnectionStrings:Bank", connectionString));
        var client = factory.CreateClient();
        Assert.True((await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Token)).IsSuccessStatusCode);

        var seen = new List<StatementLine>();
        string? cursor = null;
        do
        {
            var page = await client.GetFromJsonAsync<StatementPage>(
                "/api/v1/accounts/1/statement?from=2026-03-01&to=2026-03-07&pageSize=20" + (cursor is null ? "" : $"&cursor={cursor}"), Token);
            seen.AddRange(page!.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.True(expected > 20);
        Assert.Equal(expected, seen.Select(line => line.TransactionId).Distinct().Count());
        Assert.Equal(expected, seen.Count);
        Assert.Equal(seen.OrderByDescending(l => l.BookedAt).ThenByDescending(l => l.TransactionId), seen);
    }

    private static IDatabaseEngine Connect(string engine)
    {
        var connectionString = Environment.GetEnvironmentVariable(engine == "sqlserver" ? "DBLAB_SQLSERVER" : "DBLAB_ORACLE");
        var required = (Environment.GetEnvironmentVariable("DBLAB_REQUIRE_DATABASES") ?? "").Split(',').Contains(engine);
        Assert.SkipWhen(string.IsNullOrEmpty(connectionString) && !required, $"No connection string for {engine}.");
        Assert.False(string.IsNullOrEmpty(connectionString), $"{engine} is required but has no connection string.");
        return engine == "sqlserver" ? new SqlServerEngine(connectionString) : new OracleEngine(connectionString);
    }
}

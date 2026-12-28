using System.Globalization;
using DbLab.Bench.Engines;

namespace DbLab.Bench;

public sealed record PhaseResult(int Rows, long LogicalReads, double MedianMs, string Fingerprint, string PlanSummary, string PlanFile);

public sealed record ScenarioResult(string Id, string Title, string Technique, PhaseResult Before, PhaseResult After, double AddedMegabytes)
{
    public bool SameResult => Before.Fingerprint == After.Fingerprint;
    public double ReadReduction => (double)Before.LogicalReads / Math.Max(1, After.LogicalReads);
}

public sealed record WriteCostResult(double BaselineMs, long BaselineReads, double IndexedMs, long IndexedReads);

public sealed record EngineReport(string Engine, string Version, int Transactions, int Iterations, IReadOnlyList<ScenarioResult> Scenarios, WriteCostResult WriteCost);

public sealed class BenchmarkRunner(IDatabaseEngine engine, ScenarioCatalog catalog, DataScale scale, int iterations, string? planDirectory = null)
{
    public async Task SetupAsync(string? appPassword, CancellationToken cancellationToken)
    {
        await engine.ExecuteScriptAsync(catalog.SetupScript(engine.Name, "01-schema.sql"), cancellationToken);
        await engine.ExecuteScriptAsync(Render(catalog.SetupScript(engine.Name, "02-seed.sql")), cancellationToken);
        if (appPassword is not null && engine.Name == "sqlserver")
        {
            var script = catalog.SetupScript(engine.Name, "03-app-user.sql");
            await engine.ExecuteScriptAsync(SqlScript.Render(script, new Dictionary<string, string> { ["appPassword"] = appPassword }), cancellationToken);
        }
    }

    /// <summary>True when the tuned schema is in place. An interrupted init has no such index and starts over.</summary>
    public async Task<bool> IsInstalledAsync(CancellationToken cancellationToken)
    {
        var sql = engine.Name == "sqlserver"
            ? "SELECT COUNT(*) FROM sys.indexes WHERE name = 'ix_transactions_statement'"
            : "SELECT COUNT(*) FROM user_indexes WHERE index_name = 'IX_TRANSACTIONS_STATEMENT'";
        return Convert.ToInt32(await engine.ScalarAsync(sql, cancellationToken), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Applies every recommended index and leaves it in place.</summary>
    public async Task ApplyFixesAsync(CancellationToken cancellationToken)
    {
        foreach (var scenario in catalog.Load())
        {
            await RunOptionalAsync(scenario, "undo.sql", cancellationToken);
        }

        foreach (var scenario in catalog.Load())
        {
            if (scenario.Id == "05-keyset-paging")
            {
                continue; // Uses the same index as scenario 01.
            }

            await RunOptionalAsync(scenario, "prepare.sql", cancellationToken);
            await RunOptionalAsync(scenario, "fix.sql", cancellationToken);
        }
    }

    public async Task RemoveFixesAsync(CancellationToken cancellationToken)
    {
        foreach (var scenario in catalog.Load())
        {
            await RunOptionalAsync(scenario, "undo.sql", cancellationToken);
        }
    }

    public async Task<EngineReport> RunAsync(CancellationToken cancellationToken)
    {
        await RemoveFixesAsync(cancellationToken);
        var results = new List<ScenarioResult>();
        foreach (var scenario in catalog.Load())
        {
            results.Add(await RunScenarioAsync(scenario, cancellationToken));
        }

        var writeCost = await MeasureWriteCostAsync(cancellationToken);
        return new EngineReport(engine.Name, await engine.GetVersionAsync(cancellationToken), scale.Transactions, iterations, results, writeCost);
    }

    public async Task<ScenarioResult> RunScenarioAsync(Scenario scenario, CancellationToken cancellationToken)
    {
        // Each scenario starts from the baseline schema and cleans up, so results do not depend on the order.
        await RunOptionalAsync(scenario, "undo.sql", cancellationToken);
        try
        {
            await RunOptionalAsync(scenario, "prepare.sql", cancellationToken);
            var before = await MeasurePhaseAsync(scenario, "before", scenario.Before, cancellationToken);
            var sizeBefore = await engine.GetUsedMegabytesAsync(cancellationToken);
            await RunOptionalAsync(scenario, "fix.sql", cancellationToken);
            var sizeAfter = await engine.GetUsedMegabytesAsync(cancellationToken);
            var after = await MeasurePhaseAsync(scenario, "after", scenario.AfterParameters, cancellationToken);
            return new ScenarioResult(scenario.Id, scenario.Title, scenario.Technique[engine.Name], before, after, sizeAfter - sizeBefore);
        }
        finally
        {
            await RunOptionalAsync(scenario, "undo.sql", CancellationToken.None);
        }
    }

    private async Task<PhaseResult> MeasurePhaseAsync(Scenario scenario, string phase, IReadOnlyList<ScenarioParameter> definitions, CancellationToken cancellationToken)
    {
        var sql = catalog.Query(engine.Name, scenario, $"{phase}.sql").TrimEnd();
        var parameters = new List<BoundParameter>();
        foreach (var definition in definitions)
        {
            parameters.Add(await BindAsync(definition, cancellationToken));
        }

        // The first run compiles the plan and warms the cache; it is not counted.
        await engine.MeasureQueryAsync(sql, parameters, cancellationToken);
        var runs = new List<Measurement>();
        for (var i = 0; i < iterations; i++)
        {
            runs.Add(await engine.MeasureQueryAsync(sql, parameters, cancellationToken));
        }

        if (runs.Select(run => run.Fingerprint).Distinct().Count() != 1)
        {
            throw new InvalidOperationException($"{scenario.Id}/{phase} returned different rows between runs.");
        }

        var plan = await engine.CapturePlanAsync(sql, parameters, cancellationToken);
        var planFile = $"{scenario.Id}.{phase}.{plan.FileExtension}";
        if (planDirectory is not null)
        {
            Directory.CreateDirectory(planDirectory);
            await File.WriteAllTextAsync(Path.Combine(planDirectory, planFile), plan.Content, cancellationToken);
        }

        return new PhaseResult(
            runs[0].Rows,
            (long)Median(runs.Select(run => (double)run.LogicalReads)),
            Median(runs.Select(run => run.ElapsedMs)),
            runs[0].Fingerprint,
            plan.Summary,
            planFile);
    }

    private async Task<WriteCostResult> MeasureWriteCostAsync(CancellationToken cancellationToken)
    {
        var script = catalog.WriteCostScript(engine.Name);
        var baseline = await RepeatWritesAsync(script, cancellationToken);
        await ApplyFixesAsync(cancellationToken);
        try
        {
            var indexed = await RepeatWritesAsync(script, cancellationToken);
            return new WriteCostResult(baseline.Ms, baseline.Reads, indexed.Ms, indexed.Reads);
        }
        finally
        {
            await RemoveFixesAsync(CancellationToken.None);
        }
    }

    private async Task<(double Ms, long Reads)> RepeatWritesAsync(string script, CancellationToken cancellationToken)
    {
        await engine.MeasureRolledBackAsync(script, cancellationToken);
        var runs = new List<Measurement>();
        for (var i = 0; i < iterations; i++)
        {
            runs.Add(await engine.MeasureRolledBackAsync(script, cancellationToken));
        }

        return (Median(runs.Select(run => run.ElapsedMs)), (long)Median(runs.Select(run => (double)run.LogicalReads)));
    }

    private async Task<BoundParameter> BindAsync(ScenarioParameter definition, CancellationToken cancellationToken)
    {
        var type = engine.Name == "oracle" ? definition.OracleType ?? definition.Type : definition.Type;
        var raw = definition.Query is not null
            ? await engine.ScalarAsync(Render(definition.Query), cancellationToken)
            : Render(definition.Value ?? throw new InvalidOperationException($"Parameter '{definition.Name}' has no value."));
        object value = type switch
        {
            "int64" => Convert.ToInt64(raw, CultureInfo.InvariantCulture),
            "number" => Convert.ToDecimal(raw, CultureInfo.InvariantCulture),
            "timestamp" => Convert.ToDateTime(raw, CultureInfo.InvariantCulture),
            _ => raw,
        };
        return new BoundParameter(definition.Name, type, value);
    }

    private async Task RunOptionalAsync(Scenario scenario, string file, CancellationToken cancellationToken)
    {
        if (catalog.Optional(engine.Name, scenario, file) is { } script)
        {
            await engine.ExecuteScriptAsync(script, cancellationToken);
        }
    }

    private string Render(string text) => SqlScript.Render(text, scale.Placeholders);

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}

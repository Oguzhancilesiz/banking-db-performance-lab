using System.Text.Json;

namespace DbLab.Bench;

public sealed record ScenarioParameter(string Name, string Type, string? OracleType = null, string? Value = null, string? Query = null);

public sealed record Scenario(
    string Id,
    string Title,
    IReadOnlyDictionary<string, string> Technique,
    IReadOnlyList<ScenarioParameter> Before,
    IReadOnlyList<ScenarioParameter>? After = null)
{
    public IReadOnlyList<ScenarioParameter> AfterParameters => After ?? Before;
}

/// <summary>Finds the SQL files that ship next to the executable.</summary>
public sealed class ScenarioCatalog(string root)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ScenarioCatalog Default { get; } = new(Path.Combine(AppContext.BaseDirectory, "sql"));

    public IReadOnlyList<Scenario> Load() =>
        JsonSerializer.Deserialize<List<Scenario>>(File.ReadAllText(Path.Combine(root, "scenarios.json")), JsonOptions)
        ?? throw new InvalidOperationException("scenarios.json is empty.");

    public string SetupScript(string engine, string name) => File.ReadAllText(Path.Combine(root, engine, "setup", name));

    public string WriteCostScript(string engine) => File.ReadAllText(Path.Combine(root, engine, "write-cost.sql"));

    public string Query(string engine, Scenario scenario, string file) =>
        Optional(engine, scenario, file) ?? throw new FileNotFoundException($"{engine}/{scenario.Id}/{file} is missing.");

    /// <summary>prepare, fix and undo are optional: a scenario that only changes the query has no fix script.</summary>
    public string? Optional(string engine, Scenario scenario, string file)
    {
        var path = Path.Combine(root, engine, "scenarios", scenario.Id, file);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}

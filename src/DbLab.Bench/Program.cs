using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DbLab.Bench;
using DbLab.Bench.Engines;

const string usage = """
    dblab <init|setup|bench|apply|reset> <sqlserver|oracle> [--rows 2000000] [--iterations 5] [--out docs/results]

      init    setup and apply, only when the lab tables do not exist yet
      setup   drop and recreate the lab tables, then load synthetic data
      bench   measure every scenario before and after its fix, then restore the baseline
      apply   create every recommended index and keep it
      reset   drop every recommended index

    Connection strings come from DBLAB_SQLSERVER and DBLAB_ORACLE. When DBLAB_APP_PASSWORD is set, setup also
    creates the read-only login of the API.
    """;

if (args.Length < 2 || args[0] is not ("init" or "setup" or "bench" or "apply" or "reset") || args[1] is not ("sqlserver" or "oracle"))
{
    Console.Error.WriteLine(usage);
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
var token = cancellation.Token;

var scale = new DataScale(int.Parse(Option("--rows", "2000000"), CultureInfo.InvariantCulture));
var iterations = int.Parse(Option("--iterations", "5"), CultureInfo.InvariantCulture);
var output = Option("--out", Path.Combine("docs", "results"));

var variable = args[1] == "sqlserver" ? "DBLAB_SQLSERVER" : "DBLAB_ORACLE";
var connectionString = Environment.GetEnvironmentVariable(variable);
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine($"{variable} is not set.");
    return 2;
}

if (args[1] == "sqlserver" && (args[0] is "init" or "setup"))
{
    await SqlServerEngine.EnsureDatabaseAsync(connectionString, token);
}

await using IDatabaseEngine engine = args[1] == "sqlserver" ? new SqlServerEngine(connectionString) : new OracleEngine(connectionString);
await engine.OpenAsync(token);
var runner = new BenchmarkRunner(engine, ScenarioCatalog.Default, scale, iterations, Path.Combine(output, "plans", engine.Name));
var stopwatch = Stopwatch.StartNew();

switch (args[0])
{
    case "init" when await runner.IsInstalledAsync(token):
        Console.WriteLine("The lab tables already exist; nothing to do.");
        break;
    case "init" or "setup":
        var password = Environment.GetEnvironmentVariable("DBLAB_APP_PASSWORD");
        if (password is not null && !Regex.IsMatch(password, @"\A[A-Za-z0-9_-]{16,64}\z"))
        {
            // The password is placed in a CREATE LOGIN statement, which cannot take a parameter.
            Console.Error.WriteLine("DBLAB_APP_PASSWORD must be 16 to 64 letters, digits, '_' or '-'.");
            return 2;
        }

        await runner.SetupAsync(password, token);
        if (args[0] == "init")
        {
            await runner.ApplyFixesAsync(token);
        }

        break;
    case "apply":
        await runner.ApplyFixesAsync(token);
        break;
    case "reset":
        await runner.RemoveFixesAsync(token);
        break;
    default:
        // A benchmark against a different row count would pick wrong sample values, so the data is checked first.
        var actual = Convert.ToInt64(await engine.ScalarAsync("SELECT COUNT(*) FROM transactions", token), CultureInfo.InvariantCulture);
        if (actual != scale.Transactions)
        {
            Console.Error.WriteLine($"The database holds {actual} transactions, not {scale.Transactions}. Run setup or pass --rows {actual}.");
            return 1;
        }

        var report = await runner.RunAsync(token);
        Directory.CreateDirectory(output);
        var markdown = MarkdownReport.Render(report);
        await File.WriteAllTextAsync(Path.Combine(output, $"{engine.Name}.md"), markdown, token);
        await File.WriteAllTextAsync(Path.Combine(output, $"{engine.Name}.json"), JsonSerializer.Serialize(report, JsonOptions.Indented) + "\n", token);
        Console.WriteLine(markdown);
        if (report.Scenarios.Any(s => !s.SameResult))
        {
            Console.Error.WriteLine("At least one tuned query returned different rows.");
            return 1;
        }

        break;
}

Console.WriteLine($"{args[0]} {args[1]} finished in {stopwatch.Elapsed.TotalSeconds:N1} s");
return 0;

string Option(string name, string fallback)
{
    var index = Array.IndexOf(args, name);
    return index < 0 ? fallback : index + 1 < args.Length ? args[index + 1] : throw new ArgumentException($"{name} needs a value.");
}

internal static class JsonOptions
{
    public static readonly JsonSerializerOptions Indented = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

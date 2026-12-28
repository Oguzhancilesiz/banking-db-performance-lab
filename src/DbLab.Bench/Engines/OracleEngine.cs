using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;

namespace DbLab.Bench.Engines;

public sealed partial class OracleEngine(string connectionString) : IDatabaseEngine
{
    private readonly OracleConnection _connection = new(connectionString);

    public string Name => "oracle";

    public Task OpenAsync(CancellationToken cancellationToken) => _connection.OpenAsync(cancellationToken);

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken) =>
        ((string)await ScalarAsync("SELECT banner_full FROM v$version", cancellationToken)).ReplaceLineEndings(" ");

    public async Task ExecuteScriptAsync(string script, CancellationToken cancellationToken)
    {
        foreach (var batch in SqlScript.SplitBatches(script, "/"))
        {
            await using var command = CreateCommand(batch);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    public async Task<object> ScalarAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(sql);
        return await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("The query returned no row.");
    }

    public async Task<Measurement> MeasureQueryAsync(string sql, IReadOnlyList<BoundParameter> parameters, CancellationToken cancellationToken)
    {
        // Reading the counter costs a few block reads itself, so that constant is measured first and subtracted.
        var overheadStart = await GetSessionReadsAsync(cancellationToken);
        var before = await GetSessionReadsAsync(cancellationToken);
        var overhead = before - overheadStart;

        await using var command = CreateCommand(sql, parameters);
        var stopwatch = Stopwatch.StartNew();
        var rows = await ReadAllAsync(command, cancellationToken);
        stopwatch.Stop();

        var after = await GetSessionReadsAsync(cancellationToken);
        return new Measurement(rows.Count, after - before - overhead, stopwatch.Elapsed.TotalMilliseconds, ResultFingerprint.Compute(rows));
    }

    public async Task<ExecutionPlan> CapturePlanAsync(string sql, IReadOnlyList<BoundParameter> parameters, CancellationToken cancellationToken)
    {
        await ExecuteScriptAsync("ALTER SESSION SET statistics_level = ALL", cancellationToken);
        try
        {
            await using (var command = CreateCommand(sql, parameters))
            {
                await ReadAllAsync(command, cancellationToken);
            }

            await using var planCommand = CreateCommand("SELECT plan_table_output FROM TABLE(DBMS_XPLAN.DISPLAY_CURSOR(NULL, NULL, 'ALLSTATS LAST'))");
            var lines = (await ReadAllAsync(planCommand, cancellationToken)).Select(row => row[0] as string ?? "").ToList();
            return new ExecutionPlan(string.Join('\n', lines.Select(line => line.TrimEnd())) + "\n", "txt", Summarize(lines));
        }
        finally
        {
            await ExecuteScriptAsync("ALTER SESSION SET statistics_level = TYPICAL", CancellationToken.None);
        }
    }

    public async Task<Measurement> MeasureRolledBackAsync(string sql, CancellationToken cancellationToken)
    {
        await using var transaction = _connection.BeginTransaction();
        var before = await GetSessionReadsAsync(cancellationToken);
        await using var command = CreateCommand(sql);
        var stopwatch = Stopwatch.StartNew();
        await command.ExecuteNonQueryAsync(cancellationToken);
        stopwatch.Stop();
        var after = await GetSessionReadsAsync(cancellationToken);
        await transaction.RollbackAsync(cancellationToken);
        return new Measurement(0, after - before, stopwatch.Elapsed.TotalMilliseconds, "");
    }

    public async Task<double> GetUsedMegabytesAsync(CancellationToken cancellationToken) =>
        Convert.ToDouble(await ScalarAsync(
            "SELECT SUM(bytes) / 1048576 FROM user_segments WHERE segment_name NOT LIKE 'BIN$%'", cancellationToken), CultureInfo.InvariantCulture);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    /// <summary>Lists the plan lines that touch a table, index or materialized view.</summary>
    public static string Summarize(IEnumerable<string> planLines) =>
        string.Join(" + ", planLines
            .Select(line => AccessLine().Match(line))
            .Where(match => match.Success)
            .Select(match => $"{match.Groups["operation"].Value.Trim()} ({match.Groups["name"].Value})")
            .Distinct());

    private async Task<long> GetSessionReadsAsync(CancellationToken cancellationToken) =>
        Convert.ToInt64(await ScalarAsync(
            """
            SELECT s.value FROM v$mystat s JOIN v$statname n ON n.statistic# = s.statistic#
            WHERE n.name = 'session logical reads'
            """, cancellationToken), CultureInfo.InvariantCulture);

    private OracleCommand CreateCommand(string sql, IReadOnlyList<BoundParameter>? parameters = null)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.BindByName = true;
        command.CommandTimeout = 1800;
        command.FetchSize = 1024 * 1024;
        foreach (var parameter in parameters ?? [])
        {
            command.Parameters.Add(ToOracleParameter(parameter));
        }

        return command;
    }

    private static OracleParameter ToOracleParameter(BoundParameter parameter) => parameter.Type switch
    {
        "int64" => new OracleParameter(parameter.Name, OracleDbType.Int64, parameter.Value, ParameterDirection.Input),
        "number" => new OracleParameter(parameter.Name, OracleDbType.Decimal, parameter.Value, ParameterDirection.Input),
        "varchar" => new OracleParameter(parameter.Name, OracleDbType.Varchar2, parameter.Value, ParameterDirection.Input),
        "timestamp" => new OracleParameter(parameter.Name, OracleDbType.TimeStamp, parameter.Value, ParameterDirection.Input),
        _ => throw new NotSupportedException($"Parameter type '{parameter.Type}' is not supported by Oracle."),
    };

    private static async Task<List<object[]>> ReadAllAsync(OracleCommand command, CancellationToken cancellationToken)
    {
        var rows = new List<object[]>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new object[reader.FieldCount];
            reader.GetValues(row);
            rows.Add(row);
        }

        return rows;
    }

    [GeneratedRegex(@"^\|[* ]+\d+ \|\s*(?<operation>(?:TABLE|INDEX|MAT_VIEW)[A-Z_ ]*?)\s*\|\s*(?<name>\w+)\s*\|")]
    private static partial Regex AccessLine();
}

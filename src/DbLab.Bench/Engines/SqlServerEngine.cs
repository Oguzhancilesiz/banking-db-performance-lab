using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace DbLab.Bench.Engines;

public sealed partial class SqlServerEngine : IDatabaseEngine
{
    private readonly SqlConnection _connection;
    private readonly StringBuilder _messages = new();

    public SqlServerEngine(string connectionString)
    {
        _connection = new SqlConnection(connectionString);
        _connection.InfoMessage += (_, e) => _messages.AppendLine(e.Message);
    }

    public string Name => "sqlserver";

    public Task OpenAsync(CancellationToken cancellationToken) => _connection.OpenAsync(cancellationToken);

    /// <summary>Creates the lab database when it does not exist, using the same server and login.</summary>
    public static async Task EnsureDatabaseAsync(string connectionString, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        if (!DatabaseName().IsMatch(database))
        {
            throw new ArgumentException("The connection string must name a database made of letters, digits and underscores.");
        }

        builder.InitialCatalog = "master";
        await using var connection = new SqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        // The collation is pinned because the cost of an NVARCHAR parameter against a VARCHAR column depends on it.
        await using var command = new SqlCommand(
            $"""
             IF DB_ID('{database}') IS NULL
             BEGIN
                 CREATE DATABASE [{database}] COLLATE SQL_Latin1_General_CP1_CI_AS;
                 ALTER DATABASE [{database}] SET RECOVERY SIMPLE;
                 ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON;
             END
             """, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<string> GetVersionAsync(CancellationToken cancellationToken)
    {
        var version = (string)await ScalarAsync("SELECT @@VERSION", cancellationToken);
        return version.Split('\n')[0].Trim();
    }

    public async Task ExecuteScriptAsync(string script, CancellationToken cancellationToken)
    {
        foreach (var batch in SqlScript.SplitBatches(script, "GO"))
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
        await SetAsync("STATISTICS IO ON", cancellationToken);
        try
        {
            await using var command = CreateCommand(sql, parameters);
            _messages.Clear();
            var stopwatch = Stopwatch.StartNew();
            var rows = await ReadAllAsync(command, cancellationToken);
            stopwatch.Stop();
            return new Measurement(rows.Count, ParseLogicalReads(_messages.ToString()), stopwatch.Elapsed.TotalMilliseconds, ResultFingerprint.Compute(rows));
        }
        finally
        {
            await SetAsync("STATISTICS IO OFF", cancellationToken);
        }
    }

    public async Task<ExecutionPlan> CapturePlanAsync(string sql, IReadOnlyList<BoundParameter> parameters, CancellationToken cancellationToken)
    {
        await SetAsync("STATISTICS XML ON", cancellationToken);
        try
        {
            await using var command = CreateCommand(sql, parameters);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            string? xml = null;
            do
            {
                var isPlan = reader.FieldCount == 1 && reader.GetName(0).Contains("Showplan", StringComparison.Ordinal);
                while (await reader.ReadAsync(cancellationToken))
                {
                    xml = isPlan ? reader.GetString(0) : xml;
                }
            }
            while (await reader.NextResultAsync(cancellationToken));

            var plan = XDocument.Parse(xml ?? throw new InvalidOperationException("SQL Server returned no plan."));
            return new ExecutionPlan(plan.ToString(), "sqlplan", Summarize(plan));
        }
        finally
        {
            await SetAsync("STATISTICS XML OFF", cancellationToken);
        }
    }

    public async Task<Measurement> MeasureRolledBackAsync(string sql, CancellationToken cancellationToken)
    {
        const string readsSql = "SELECT logical_reads FROM sys.dm_exec_sessions WHERE session_id = @@SPID";
        await ExecuteScriptAsync("SET XACT_ABORT ON; BEGIN TRANSACTION", cancellationToken);
        try
        {
            var before = (long)await ScalarAsync(readsSql, cancellationToken);
            await using var command = CreateCommand(sql);
            var stopwatch = Stopwatch.StartNew();
            await command.ExecuteNonQueryAsync(cancellationToken);
            stopwatch.Stop();
            var after = (long)await ScalarAsync(readsSql, cancellationToken);
            return new Measurement(0, after - before, stopwatch.Elapsed.TotalMilliseconds, "");
        }
        finally
        {
            await ExecuteScriptAsync("IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION", CancellationToken.None);
        }
    }

    public async Task<double> GetUsedMegabytesAsync(CancellationToken cancellationToken) =>
        Convert.ToDouble(await ScalarAsync(
            """
            SELECT CAST(SUM(p.used_page_count) * 8 / 1024.0 AS float)
            FROM sys.dm_db_partition_stats AS p JOIN sys.tables AS t ON t.object_id = p.object_id
            """, cancellationToken), CultureInfo.InvariantCulture);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    /// <summary>Sums "logical reads" and "lob logical reads" (columnstore segments are LOBs) of every table.</summary>
    public static long ParseLogicalReads(string messages) =>
        LogicalReads().Matches(messages).Sum(match => long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));

    /// <summary>Lists scans, seeks and lookups with the index each one uses.</summary>
    public static string Summarize(XDocument plan)
    {
        var ns = plan.Root!.Name.Namespace;
        var access = plan.Descendants(ns + "RelOp")
            .Select(op => (Operator: op, Target: op.Elements().Elements(ns + "Object").FirstOrDefault()))
            .Where(x => x.Target is not null)
            .Select(x =>
            {
                var isLookup = x.Operator.Elements().Any(e => (string?)e.Attribute("Lookup") is "1" or "true");
                var name = ((string?)x.Target!.Attribute("Index") ?? (string?)x.Target.Attribute("Table") ?? "").Trim('[', ']');
                var kind = isLookup ? "Key Lookup" : (string?)x.Operator.Attribute("PhysicalOp");
                return $"{kind} ({name})";
            });
        return string.Join(" + ", access.Distinct());
    }

    private Task SetAsync(string option, CancellationToken cancellationToken) =>
        ExecuteScriptAsync($"SET {option}", cancellationToken);

    private SqlCommand CreateCommand(string sql, IReadOnlyList<BoundParameter>? parameters = null)
    {
        var command = new SqlCommand(sql, _connection) { CommandTimeout = 1800 };
        foreach (var parameter in parameters ?? [])
        {
            command.Parameters.Add(ToSqlParameter(parameter));
        }

        return command;
    }

    private static SqlParameter ToSqlParameter(BoundParameter parameter) => parameter.Type switch
    {
        "int64" => new SqlParameter(parameter.Name, SqlDbType.BigInt) { Value = parameter.Value },
        "varchar" => new SqlParameter(parameter.Name, SqlDbType.VarChar, 16) { Value = parameter.Value },
        "nvarchar" => new SqlParameter(parameter.Name, SqlDbType.NVarChar, 16) { Value = parameter.Value },
        "timestamp" => new SqlParameter(parameter.Name, SqlDbType.DateTime2) { Scale = 3, Value = parameter.Value },
        _ => throw new NotSupportedException($"Parameter type '{parameter.Type}' is not supported by SQL Server."),
    };

    private static async Task<List<object[]>> ReadAllAsync(SqlCommand command, CancellationToken cancellationToken)
    {
        var rows = new List<object[]>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new object[reader.FieldCount];
            reader.GetValues(row);
            rows.Add(row);
        }

        // STATISTICS IO arrives after the rows, so the stream has to be read to its end.
        await reader.NextResultAsync(cancellationToken);
        return rows;
    }

    [GeneratedRegex(@"(?<=[ ,.])(?:lob )?logical reads (\d+)")]
    private static partial Regex LogicalReads();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{0,60}$")]
    private static partial Regex DatabaseName();
}

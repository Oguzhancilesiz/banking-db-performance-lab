namespace DbLab.Bench.Engines;

public sealed record BoundParameter(string Name, string Type, object Value);

/// <param name="Rows">Rows returned to the client.</param>
/// <param name="LogicalReads">8 KB pages (SQL Server) or blocks (Oracle) read from memory. Independent of disk speed.</param>
public sealed record Measurement(int Rows, long LogicalReads, double ElapsedMs, string Fingerprint);

/// <param name="Content">Full plan: XML showplan for SQL Server, DBMS_XPLAN text for Oracle.</param>
/// <param name="Summary">Operators that touch data, for the results table.</param>
public sealed record ExecutionPlan(string Content, string FileExtension, string Summary);

public interface IDatabaseEngine : IAsyncDisposable
{
    string Name { get; }

    Task OpenAsync(CancellationToken cancellationToken);
    Task<string> GetVersionAsync(CancellationToken cancellationToken);
    Task ExecuteScriptAsync(string script, CancellationToken cancellationToken);
    Task<object> ScalarAsync(string sql, CancellationToken cancellationToken);
    Task<Measurement> MeasureQueryAsync(string sql, IReadOnlyList<BoundParameter> parameters, CancellationToken cancellationToken);
    Task<ExecutionPlan> CapturePlanAsync(string sql, IReadOnlyList<BoundParameter> parameters, CancellationToken cancellationToken);

    /// <summary>Runs a data-changing batch, measures it and rolls it back.</summary>
    Task<Measurement> MeasureRolledBackAsync(string sql, CancellationToken cancellationToken);

    /// <summary>Space used by the lab schema, to report what an index costs.</summary>
    Task<double> GetUsedMegabytesAsync(CancellationToken cancellationToken);
}

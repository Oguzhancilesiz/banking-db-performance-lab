using System.Data;
using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Statement.Api;

public sealed record StatementLine(long TransactionId, DateTime BookedAt, string Direction, decimal Amount, string TypeCode);

public sealed record StatementQuery(long AccountId, DateOnly From, DateOnly To, StatementCursor? Cursor, int PageSize);

public interface IStatementRepository
{
    Task<bool> AccountExistsAsync(long accountId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StatementLine>> GetPageAsync(StatementQuery query, CancellationToken cancellationToken);
    Task PingAsync(CancellationToken cancellationToken);
}

/// <summary>Serves statements with the covering index of scenario 01 and the keyset paging of scenario 05.</summary>
public sealed partial class StatementRepository(string connectionString, TimeSpan slowQueryThreshold, ILogger<StatementRepository> logger) : IStatementRepository
{
    private const string FirstPageSql =
        """
        SELECT TOP (@take) transaction_id AS TransactionId, booked_at AS BookedAt, direction AS Direction,
               amount AS Amount, type_code AS TypeCode
        FROM dbo.transactions
        WHERE account_id = @accountId AND booked_at >= @from AND booked_at < @to
        ORDER BY booked_at DESC, transaction_id DESC
        """;

    private const string NextPageSql =
        """
        SELECT TOP (@take) transaction_id AS TransactionId, booked_at AS BookedAt, direction AS Direction,
               amount AS Amount, type_code AS TypeCode
        FROM dbo.transactions
        WHERE account_id = @accountId AND booked_at >= @from AND booked_at <= @lastBookedAt
          AND (booked_at < @lastBookedAt OR transaction_id < @lastId)
        ORDER BY booked_at DESC, transaction_id DESC
        """;

    public Task<bool> AccountExistsAsync(long accountId, CancellationToken cancellationToken) =>
        TimedAsync("AccountExists", connection => connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.accounts WHERE account_id = @accountId) THEN 1 ELSE 0 END AS bit)",
            new { accountId }, cancellationToken: cancellationToken)), cancellationToken);

    public async Task<IReadOnlyList<StatementLine>> GetPageAsync(StatementQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        // Types are explicit: letting the driver guess is how scenario 03 happens.
        var parameters = new DynamicParameters();
        parameters.Add("take", query.PageSize, DbType.Int32);
        parameters.Add("accountId", query.AccountId, DbType.Int64);
        parameters.Add("from", query.From.ToDateTime(TimeOnly.MinValue), DbType.DateTime2, scale: 3);
        if (query.Cursor is { } cursor)
        {
            parameters.Add("lastBookedAt", cursor.BookedAt, DbType.DateTime2, scale: 3);
            parameters.Add("lastId", cursor.TransactionId, DbType.Int64);
        }
        else
        {
            parameters.Add("to", query.To.AddDays(1).ToDateTime(TimeOnly.MinValue), DbType.DateTime2, scale: 3);
        }

        var sql = query.Cursor is null ? FirstPageSql : NextPageSql;
        return await TimedAsync("GetStatementPage", async connection =>
            (await connection.QueryAsync<StatementLine>(new CommandDefinition(sql, parameters, cancellationToken: cancellationToken))).AsList(),
            cancellationToken);
    }

    public Task PingAsync(CancellationToken cancellationToken) =>
        TimedAsync("Ping", connection => connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT 1", commandTimeout: 3, cancellationToken: cancellationToken)), cancellationToken);

    private async Task<T> TimedAsync<T>(string queryName, Func<SqlConnection, Task<T>> run, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var started = Stopwatch.GetTimestamp();
        try
        {
            return await run(connection);
        }
        finally
        {
            var elapsed = Stopwatch.GetElapsedTime(started);
            if (elapsed >= slowQueryThreshold)
            {
                LogSlowQuery(queryName, elapsed.TotalMilliseconds, slowQueryThreshold.TotalMilliseconds);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Slow query {QueryName} took {ElapsedMs} ms (threshold {ThresholdMs} ms)")]
    private partial void LogSlowQuery(string queryName, double elapsedMs, double thresholdMs);
}

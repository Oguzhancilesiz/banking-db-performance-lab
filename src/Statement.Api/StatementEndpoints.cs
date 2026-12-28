namespace Statement.Api;

public sealed record StatementPage(IReadOnlyList<StatementLine> Items, string? NextCursor);

public static class StatementEndpoints
{
    public const int MaxPageSize = 200;
    public const int MaxRangeDays = 366;

    public static void MapStatementEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/accounts/{accountId:long:min(1)}/statement", GetStatementAsync);

    private static async Task<IResult> GetStatementAsync(
        long accountId, DateOnly from, DateOnly to, IStatementRepository repository, CancellationToken cancellationToken,
        string? cursor = null, int pageSize = 50)
    {
        var errors = new Dictionary<string, string[]>();
        if (to < from || to.DayNumber - from.DayNumber > MaxRangeDays || to == DateOnly.MaxValue)
        {
            errors["to"] = [$"Must be on or after 'from' and at most {MaxRangeDays} days later."];
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Must be between 1 and {MaxPageSize}."];
        }

        StatementCursor? position = null;
        if (cursor is not null
            && (!StatementCursor.TryDecode(cursor, out position)
                || DateOnly.FromDateTime(position!.BookedAt) < from
                || DateOnly.FromDateTime(position.BookedAt) > to))
        {
            errors["cursor"] = ["Is not a cursor of this statement."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        if (!await repository.AccountExistsAsync(accountId, cancellationToken))
        {
            return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Account not found.");
        }

        // One extra row tells whether another page exists, without a COUNT over the whole range.
        var rows = await repository.GetPageAsync(new StatementQuery(accountId, from, to, position, pageSize + 1), cancellationToken);
        var items = rows.Take(pageSize).ToList();
        var next = rows.Count > pageSize ? new StatementCursor(items[^1].BookedAt, items[^1].TransactionId).Encode() : null;
        return Results.Ok(new StatementPage(items, next));
    }
}

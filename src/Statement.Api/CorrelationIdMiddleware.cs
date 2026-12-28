using System.Text.RegularExpressions;
using Serilog.Context;

namespace Statement.Api;

/// <summary>Gives every request an id that appears in the response header and in each log line.</summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        // A caller's id is accepted only in a strict format, so it cannot inject text into logs or headers.
        var supplied = context.Request.Headers[HeaderName].ToString();
        var id = ValidId().IsMatch(supplied) ? supplied : Guid.NewGuid().ToString("N");
        context.Response.Headers[HeaderName] = id;
        using (LogContext.PushProperty("CorrelationId", id))
        {
            await next(context);
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9-]{8,64}\z")]
    private static partial Regex ValidId();
}

using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Statement.Api;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

// One JSON object per line on stdout; the platform's collector (ELK, Splunk, Loki...) picks it up from there.
builder.Services.AddSerilog((services, logger) => logger
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "statement-api")
    .Enrich.With<SensitiveDataEnricher>()
    .ReadFrom.Services(services)
    .WriteTo.Console(new RenderedCompactJsonFormatter()));

builder.Services.AddProblemDetails();
builder.Services.AddSingleton<IStatementRepository>(services => new StatementRepository(
    builder.Configuration.GetConnectionString("Bank")
        ?? throw new InvalidOperationException("ConnectionStrings__Bank is not set."),
    TimeSpan.FromMilliseconds(builder.Configuration.GetValue("Logging:SlowQueryMs", 200)),
    services.GetRequiredService<ILogger<StatementRepository>>()));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

var app = builder.Build();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseSerilogRequestLogging(options => options.GetLevel = (context, _, exception) =>
    exception is not null || context.Response.StatusCode >= 500 ? LogEventLevel.Error
    : context.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal) ? LogEventLevel.Debug
    : LogEventLevel.Information);
app.UseExceptionHandler();
app.UseStatusCodePages();

// Liveness says the process runs; readiness also needs the database. A database outage must not restart every pod.
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });
app.MapStatementEndpoints();
app.Run();

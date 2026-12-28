using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Statement.Api;

namespace DbLab.Tests;

public sealed class ApiTests : IDisposable
{
    private readonly FakeRepository _repository = new();
    private readonly CollectingSink _logs = new();
    private readonly WebApplicationFactory<DatabaseHealthCheck> _factory;

    public ApiTests() => _factory = new WebApplicationFactory<DatabaseHealthCheck>().WithWebHostBuilder(host =>
        host.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStatementRepository>(_repository);
            services.AddSingleton<ILogEventSink>(_logs);
        }));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Paging_visits_every_row_once_even_when_booking_times_are_equal()
    {
        var client = _factory.CreateClient();
        var seen = new List<long>();
        string? cursor = null;
        do
        {
            var page = await client.GetFromJsonAsync<StatementPage>(
                "/api/v1/accounts/1/statement?from=2026-03-01&to=2026-03-31&pageSize=3" + (cursor is null ? "" : $"&cursor={cursor}"), Token);
            seen.AddRange(page!.Items.Select(item => item.TransactionId));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal([7, 6, 5, 4, 3, 2, 1], seen);
    }

    [Theory]
    [InlineData("from=2026-03-31&to=2026-03-01")]
    [InlineData("from=2020-01-01&to=2026-03-01")]
    [InlineData("from=2026-03-01&to=2026-03-31&pageSize=0")]
    [InlineData("from=2026-03-01&to=2026-03-31&pageSize=201")]
    [InlineData("from=2026-03-01&to=2026-03-31&cursor=%27%3BDROP")]
    [InlineData("from=2026-03-01&to=9999-12-31")]
    public async Task Invalid_input_is_rejected_before_the_database_is_used(string query)
    {
        var response = await _factory.CreateClient().GetAsync(new Uri($"/api/v1/accounts/1/statement?{query}", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _repository.Calls);
    }

    [Fact]
    public async Task Unknown_account_is_404()
    {
        var response = await _factory.CreateClient().GetAsync(new Uri("/api/v1/accounts/2/statement?from=2026-03-01&to=2026-03-31", UriKind.Relative), Token);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("order-12345678", true)]
    [InlineData("short", false)]
    [InlineData("bad value; with spaces", false)]
    public async Task Correlation_id_is_returned_and_logged_and_untrusted_values_are_replaced(string supplied, bool accepted)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(CorrelationIdMiddleware.HeaderName, supplied);
        var response = await client.GetAsync(new Uri("/api/v1/accounts/1/statement?from=2026-03-01&to=2026-03-31", UriKind.Relative), Token);

        var returned = Assert.Single(response.Headers.GetValues(CorrelationIdMiddleware.HeaderName));
        Assert.Equal(accepted, returned == supplied);
        Assert.Contains(_logs.Events, e => e.Properties.TryGetValue("CorrelationId", out var id) && id is ScalarValue { Value: string text } && text == returned);
    }

    [Fact]
    public async Task Database_outage_fails_readiness_but_not_liveness_and_hides_details()
    {
        _repository.IsDown = true;
        var client = _factory.CreateClient();
        var live = await client.GetAsync(new Uri("/health/live", UriKind.Relative), Token);
        var ready = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), Token);
        var statement = await client.GetAsync(new Uri("/api/v1/accounts/1/statement?from=2026-03-01&to=2026-03-31", UriKind.Relative), Token);

        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, statement.StatusCode);
        Assert.DoesNotContain("secret-host", await statement.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("IBAN TR000999900000000000000001 used", "IBAN TR00****0001 used")]
    [InlineData("TR00 0999 9000 0000 0000 0000 01", "TR00****0001")]
    [InlineData("card 4111 1111 1111 1111", "card ****1111")]
    [InlineData("account 42, 1500 rows", "account 42, 1500 rows")]
    public void Mask_hides_ibans_and_card_numbers_only(string input, string expected) =>
        Assert.Equal(expected, SensitiveData.Mask(input));

    [Fact]
    public void Enricher_masks_every_log_property()
    {
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration().Enrich.With<SensitiveDataEnricher>().WriteTo.Sink(sink).CreateLogger();
        logger.Information("Transfer to {Iban}", "TR000999900000000000000001");
        Assert.Equal("Transfer to \"TR00****0001\"", Assert.Single(sink.Events).RenderMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("")]
    [InlineData("%%%")]
    [InlineData("MjAyNg")]
    public void Malformed_cursors_are_rejected(string text) => Assert.False(StatementCursor.TryDecode(text, out _));

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<LogEvent> _events = new();
        public IReadOnlyCollection<LogEvent> Events => _events;
        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
    }

    private sealed class FakeRepository : IStatementRepository
    {
        // Rows 3 to 6 share one booking time, which is where naive paging loses or repeats rows.
        private readonly StatementLine[] _rows = [.. Enumerable.Range(1, 7).Select(id =>
            new StatementLine(id, new DateTime(2026, 3, id is >= 3 and <= 6 ? 5 : id, 12, 0, 0), "D", id, "FAST"))];

        public bool IsDown { get; set; }
        public int Calls { get; private set; }

        public Task<bool> AccountExistsAsync(long accountId, CancellationToken cancellationToken)
        {
            Calls++;
            return IsDown ? throw new InvalidOperationException("Cannot reach secret-host") : Task.FromResult(accountId == 1);
        }

        public Task<IReadOnlyList<StatementLine>> GetPageAsync(StatementQuery query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StatementLine>>([.. _rows
                .Where(r => query.Cursor is not { } c || r.BookedAt < c.BookedAt || (r.BookedAt == c.BookedAt && r.TransactionId < c.TransactionId))
                .OrderByDescending(r => r.BookedAt).ThenByDescending(r => r.TransactionId)
                .Take(query.PageSize)]);

        public Task PingAsync(CancellationToken cancellationToken) =>
            IsDown ? throw new InvalidOperationException("Cannot reach secret-host") : Task.CompletedTask;
    }
}

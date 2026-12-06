using System.Net;
using System.Net.Http.Json;
using System.Web;
using LunchMoney.Api;
using LunchMoney.Core;
using Shouldly;
using Xunit;

namespace LunchMoney.Tests;

public sealed class TransactionReaderTests
{
    private static readonly AccessProfile Profile = new(7,
        [new("shared", AccountType.Plaid, 42, Amount: false, Payee: false, Category: false)], "test");

    [Fact]
    public async Task Refit_sends_only_scoped_GETs_and_projects_only_the_date()
    {
        using var backend = new RecordingBackend();
        using var http = Client(backend);
        var reader = new TransactionReader(Profile, LunchMoneyClient.Create(http), _ => Task.FromResult("fake-token"));
        var result = await Query(reader);
        result.Transactions.Single().Keys.ShouldBe(["date"]);
        backend.Requests.Select(r => r.Method).ShouldBe([HttpMethod.Get, HttpMethod.Get]);
        backend.Requests.Select(r => r.Uri.GetLeftPart(UriPartial.Path)).ShouldBe([
            "https://api.lunchmoney.dev/v2/me", "https://api.lunchmoney.dev/v2/transactions"
        ]);
        backend.Requests[0].Uri.Query.ShouldBeEmpty();
        var query = HttpUtility.ParseQueryString(backend.Requests[1].Uri.Query);
        var expected = new Dictionary<string, string>
        {
            ["plaid_account_id"] = "42", ["start_date"] = "2026-01-01", ["end_date"] = "2026-01-31",
            ["limit"] = "50", ["offset"] = "0", ["is_pending"] = "false", ["include_group_children"] = "true",
            ["include_split_parents"] = "false", ["include_children"] = "false", ["include_files"] = "false",
            ["include_metadata"] = "false"
        };
        query.AllKeys.Order().ShouldBe(expected.Keys.Order());
        foreach (var (key, value) in expected)
            query[key].ShouldBe(value);
    }

    [Theory]
    [InlineData("unknown", "2026-01-01", false, 50, 0)]
    [InlineData("shared", "2026-01-01", true, 50, 0)]
    [InlineData("shared", "2026-1-1", false, 50, 0)]
    [InlineData("shared", "2025-01-01", false, 50, 0)]
    [InlineData("shared", "2026-02-01", false, 50, 0)]
    [InlineData("shared", "2026-01-01", false, 101, 0)]
    [InlineData("shared", "2026-01-01", false, 50, -1)]
    public async Task Denied_queries_make_no_requests(string alias, string start, bool filter, int limit, int offset)
    {
        using var backend = new RecordingBackend();
        using var http = Client(backend);
        var reader = new TransactionReader(Profile, LunchMoneyClient.Create(http),
            _ => throw new InvalidOperationException("Denied queries must not access the credential."));
        await Should.ThrowAsync<QueryException>(() =>
            reader.ReadAsync(alias, start, "2026-01-31", filter, limit, offset, default));
        backend.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(8, 42, 1, "Budget unavailable.")]
    [InlineData(7, 99, 2, "Invalid upstream response.")]
    public async Task Wrong_budget_or_foreign_row_fails_closed(int budget, int account, int count, string message)
    {
        using var backend = new RecordingBackend(budget, account);
        using var http = Client(backend);
        var reader = new TransactionReader(Profile, LunchMoneyClient.Create(http), _ => Task.FromResult("fake-token"));
        var error = await Should.ThrowAsync<QueryException>(() => Query(reader));
        error.Message.ShouldBe(message);
        backend.Requests.Count.ShouldBe(count);
    }

    private static Task<TransactionPage> Query(TransactionReader reader) =>
        reader.ReadAsync("shared", "2026-01-01", "2026-01-31", false, 50, 0, default);

    private static HttpClient Client(HttpMessageHandler handler) =>
        new(new ReadOnlyApiHandler(handler)) { BaseAddress = new Uri("https://api.lunchmoney.dev") };

    private sealed class RecordingBackend(int budget = 7, int account = 42) : HttpMessageHandler
    {
        public List<(HttpMethod Method, Uri Uri)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            Requests.Add((request.Method, uri));
            object body = uri.AbsolutePath switch
            {
                "/v2/me" => new { account_id = budget },
                "/v2/transactions" => new
                {
                    transactions = new[] { new { date = "2026-01-02", amount = "0.0100", currency = "usd",
                        payee = "Private shop", category_id = 4, plaid_account_id = account,
                        manual_account_id = (int?)null, is_group_parent = false, is_pending = false,
                        children = new[] { new { notes = "Private detail" } } } },
                    has_more = false
                },
                _ => throw new InvalidOperationException("Unexpected API route.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }
}

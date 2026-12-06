using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using LunchMoney.Api;
using LunchMoney.Core;
using LunchMoney.Mcp;
using ModelContextProtocol;
using Shouldly;
using Xunit;

namespace LunchMoney.Tests;

public sealed class ApiBoundaryTests
{
    private static readonly AccessProfile Profile = new(7, [new("shared", AccountType.Manual, 42, true, true, true)], "test");

    [Theory]
    [InlineData("POST", "https://api.lunchmoney.dev/v2/transactions")]
    [InlineData("GET", "https://api.lunchmoney.dev/v2/transactions/3")]
    [InlineData("GET", "https://elsewhere.invalid/v2/me")]
    [InlineData("GET", "http://api.lunchmoney.dev/v2/me")]
    public async Task Denies_unapproved_routes_before_transport(string method, string uri)
    {
        using var http = Client(_ => throw new InvalidOperationException("Transport reached."));
        using var request = new HttpRequestMessage(new HttpMethod(method), uri);
        request.Options.Set(new HttpRequestOptionsKey<string>("LunchMoney.Bearer"), "fake");
        await Should.ThrowAsync<HttpRequestException>(() => http.SendAsync(request));
    }

    [Fact]
    public async Task Concurrent_calls_keep_their_own_verified_token_until_both_GETs_complete()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int identities = 0, lookups = 0;
        var seen = new System.Collections.Concurrent.ConcurrentBag<(string?, string)>();
        using var http = new HttpClient(new ReadOnlyApiHandler(new AsyncBackend(async (request, ct) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            seen.Add((request.Headers.Authorization?.Parameter, path));
            if (path == "/v2/me")
            {
                if (Interlocked.Increment(ref identities) == 2) gate.SetResult();
                await gate.Task.WaitAsync(ct);
                return Json(new { account_id = 7 });
            }
            return Json(new { transactions = Array.Empty<object>(), has_more = false });
        }))) { BaseAddress = new Uri("https://api.lunchmoney.dev") };
        var reader = new TransactionReader(Profile, LunchMoneyClient.Create(http),
            _ => Task.FromResult($"fake-{Interlocked.Increment(ref lookups)}"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task Query() => reader.ReadAsync("shared", "2026-01-01", "2026-01-01", false, 1, 0, timeout.Token);
        await Task.WhenAll(Query(), Query());
        lookups.ShouldBe(2);
        foreach (var token in new[] { "fake-1", "fake-2" })
            seen.Where(r => r.Item1 == token).Select(r => r.Item2).Order().ShouldBe(["/v2/me", "/v2/transactions"]);
    }

    [Theory]
    [InlineData(429, "Rate limited. Retry after 12 seconds.")]
    [InlineData(302, "Upstream request failed.")]
    [InlineData(401, "Upstream request failed.")]
    [InlineData(200, "Upstream request failed.")]
    public async Task Errors_return_only_safe_details(int status, string message)
    {
        using var http = Client(_ =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent("synthetic financial data and fake-token")
            };
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(12));
            response.Headers.Location = new Uri("https://elsewhere.invalid/");
            return response;
        });
        var tools = new LunchMoneyTools(new TransactionReader(Profile, LunchMoneyClient.Create(http), _ => Task.FromResult("fake-token")));
        var error = await Should.ThrowAsync<McpException>(() => tools.ListTransactions("shared", "2026-01-01", "2026-01-01"));
        error.Message.ShouldBe(message);
    }

    [Fact]
    public async Task Oversize_body_rejected_before_valid_JSON_is_parsed()
    {
        using var http = Client(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(new string(' ', 2 * 1024 * 1024) + """{"account_id":7}""", Encoding.UTF8, "application/json")
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v2/me");
        request.Options.Set(new HttpRequestOptionsKey<string>("LunchMoney.Bearer"), "fake");
        await Should.ThrowAsync<HttpRequestException>(() => http.SendAsync(request));
    }

    private static HttpResponseMessage Json(object body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new ReadOnlyApiHandler(new AsyncBackend((request, _) => Task.FromResult(respond(request)))))
        { BaseAddress = new Uri("https://api.lunchmoney.dev") };

    private sealed class AsyncBackend(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => respond(request, token);
    }
}

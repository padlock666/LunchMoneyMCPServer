using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;
using LunchMoney.Api;
using LunchMoney.Core;
using Shouldly;
using Xunit;

namespace LunchMoney.Tests;

public sealed class AccountScopeTests
{
    [Fact]
    public async Task Changing_the_other_account_preserves_all_visible_pages_including_group_and_split_parts()
    {
        using var ledger = new Ledger();
        var grouped = Row("group member");
        grouped["group_parent_id"] = 91;
        var split = Row("split part");
        split["split_parent_id"] = 92;
        split["files"] = new JsonArray("private file");
        var other = Row("unshared group member");
        other["group_parent_id"] = 91;
        other["manual_account_id"] = null;
        other["plaid_account_id"] = 42;
        ledger.Rows.AddRange([other, grouped, split]);
        using var http = Client(ledger);
        var reader = Reader(http);

        async Task<string[]> Pages()
        {
            var pages = new List<string>();
            int? offset = 0;
            do
            {
                var page = await reader.ReadAsync("house", "2026-01-01", "2026-01-31", false, 1, offset.Value, default);
                var row = page.Transactions.Single();
                row.Keys.Order().ShouldBe(["date", "payee"]);
                pages.Add(JsonSerializer.Serialize(page));
                offset = page.NextOffset;
            } while (offset.HasValue);
            return pages.ToArray();
        }

        var original = await Pages();
        original.Length.ShouldBe(2);
        original[0].ShouldContain("group member");
        original[1].ShouldContain("split part");
        other["amount"] = "9999.0000";
        other["payee"] = "changed";
        ledger.Rows.Insert(0, other.DeepClone().AsObject());
        (await Pages()).ShouldBe(original);
    }

    [Theory]
    [InlineData("plaid_account_id", "42")]
    [InlineData("manual_account_id", "null")]
    [InlineData("is_group_parent", "true")]
    [InlineData("is_split_parent", "true")]
    [InlineData("is_pending", "true")]
    [InlineData("date", "\"2026-02-01\"")]
    [InlineData("category_id", "4")]
    public async Task One_invalid_row_after_a_valid_row_rejects_the_entire_page(string field, string jsonValue)
    {
        using var ledger = new Ledger { IgnoreFilter = true };
        var invalid = Row("private");
        invalid[field] = JsonNode.Parse(jsonValue);
        ledger.Rows.AddRange([Row("allowed"), invalid]);
        using var http = Client(ledger);
        var reader = new TransactionReader(new(7, [new("house", AccountType.Manual, 42, true, true, true)], "test"),
            LunchMoneyClient.Create(http), _ => Task.FromResult("fake"));
        var error = await Should.ThrowAsync<QueryException>(() =>
            reader.ReadAsync("house", "2026-01-01", "2026-01-31", true, 50, 0, default));
        error.Message.ShouldBe("Invalid upstream response.");
    }

    private static JsonObject Row(string payee) => new()
    {
        ["date"] = "2026-01-03", ["amount"] = "12.0000", ["currency"] = "eur", ["payee"] = payee,
        ["category_id"] = null, ["manual_account_id"] = 42, ["plaid_account_id"] = null,
        ["is_pending"] = false, ["is_group_parent"] = false
    };

    private static TransactionReader Reader(HttpClient http) => new(
        new(7, [new("house", AccountType.Manual, 42, false, true, false)], "test"),
        LunchMoneyClient.Create(http), _ => Task.FromResult("fake"));

    private static HttpClient Client(Ledger ledger) => new(new ReadOnlyApiHandler(ledger))
        { BaseAddress = new Uri("https://api.lunchmoney.dev") };

    private sealed class Ledger : HttpMessageHandler
    {
        public List<JsonObject> Rows { get; } = [];
        public bool IgnoreFilter { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath == "/v2/me")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { account_id = 7 }) });
            var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
            var limit = int.Parse(query["limit"]!);
            var rows = Rows.Where(r => IgnoreFilter || r["manual_account_id"]?.ToString() == query["manual_account_id"])
                .Skip(int.Parse(query["offset"]!)).ToArray();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { transactions = rows.Take(limit), has_more = rows.Length > limit })
            });
        }
    }
}

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Web;

namespace LunchMoney.Mcp;

/// <summary>In-memory HTTP endpoint used while the live credential and profile boundary is being built.</summary>
internal sealed class DemoBackend : HttpMessageHandler
{
    internal const string Token = "synthetic-demo-token";
    internal const long BudgetId = 123;

    private sealed record DemoRow(string Date, string Amount, string Payee, int? CategoryId,
        int? ManualAccountId, int? PlaidAccountId)
    {
        public string Currency => "eur";
        public bool IsPending => false;
        public bool IsGroupParent => false;
    }

    private static readonly DemoRow[] Rows =
    [
        new("2026-01-03", "12.5000", "Demo greengrocer", null, 42, null),
        new("2026-01-04", "7.2500", "Demo baker", 3, 42, null),
        new("2026-01-05", "99.0000", "Excluded shop", null, null, 42)
    ];

    private static readonly JsonSerializerOptions WireOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri!;
        if (request.Method != HttpMethod.Get || uri.GetLeftPart(UriPartial.Authority) != "https://api.lunchmoney.dev")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        if (request.Headers.Authorization?.ToString() != $"Bearer {Token}")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        return Task.FromResult(uri.AbsolutePath switch
        {
            "/v2/me" => Ok(new { account_id = BudgetId }),
            "/v2/transactions" => Transactions(uri),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
    }

    private static HttpResponseMessage Transactions(Uri uri)
    {
        var query = HttpUtility.ParseQueryString(uri.Query);
        if (!int.TryParse(query["limit"], out var limit) || !int.TryParse(query["offset"], out var offset)
            || query["is_pending"] != "false" || query["include_group_children"] != "true"
            || query["include_split_parents"] != "false" || query["include_children"] != "false"
            || query["include_files"] != "false" || query["include_metadata"] != "false")
            return new(HttpStatusCode.BadRequest);

        var matches = Rows.Where(row =>
            row.ManualAccountId?.ToString(CultureInfo.InvariantCulture) == query["manual_account_id"]
            && row.PlaidAccountId?.ToString(CultureInfo.InvariantCulture) == query["plaid_account_id"]
            && string.CompareOrdinal(row.Date, query["start_date"]) >= 0
            && string.CompareOrdinal(row.Date, query["end_date"]) <= 0
            && (query["category_id"] is null || query["category_id"] == "0" && row.CategoryId is null))
            .Skip(offset).ToArray();
        return Ok(new { transactions = matches.Take(limit), has_more = matches.Length > limit });
    }

    private static HttpResponseMessage Ok<T>(T body) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(body, options: WireOptions) };
}

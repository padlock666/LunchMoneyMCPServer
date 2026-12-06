using System.Globalization;
using System.Text.Json.Serialization;
using LunchMoney.Api;

namespace LunchMoney.Core;

public sealed record AccountView(string Alias, string[] Fields);
public sealed record AccountList(AccountView[] Accounts);
public sealed record TransactionPage(
    IReadOnlyList<Dictionary<string, object?>> Transactions,
    [property: JsonPropertyName("next_offset"), JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? NextOffset);

public sealed class QueryException(string message) : Exception(message);

public delegate Task<string> ReadToken(CancellationToken cancellationToken);

public sealed class TransactionReader(AccessProfile profile, ILunchMoneyApi api, ReadToken readToken)
{
    public AccountList ListAccounts() =>
        new(profile.Accounts.Select(a => new AccountView(a.Alias, a.Fields)).ToArray());

    public async Task<TransactionPage> ReadAsync(string alias, string startDate, string endDate,
        bool uncategorizedOnly, int limit, int offset, CancellationToken cancellationToken)
    {
        var account = profile.Accounts.SingleOrDefault(a => a.Alias == alias)
            ?? throw new QueryException("Unknown account.");
        if (uncategorizedOnly && !account.Category)
            throw new QueryException("Category filtering is unavailable for this account.");
        if (!ParseDate(startDate, out var start) || !ParseDate(endDate, out var end)
            || end < start || end.DayNumber - start.DayNumber >= 366)
            throw new QueryException("Use an inclusive YYYY-MM-DD range of 1 to 366 days.");
        if (limit is < 1 or > 100 || offset < 0)
            throw new QueryException("Use a limit of 1 to 100 and a nonnegative offset.");

        var token = await readToken(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var identity = await api.GetIdentityAsync(token, cancellationToken);
        if (identity?.AccountId != profile.BudgetId)
            throw new QueryException("Budget unavailable.");

        int? manualId = account.Type == AccountType.Manual ? account.Id : null;
        int? plaidId = account.Type == AccountType.Plaid ? account.Id : null;
        cancellationToken.ThrowIfCancellationRequested();
        var page = await api.GetTransactionsAsync(startDate, endDate, manualId, plaidId,
            uncategorizedOnly ? 0 : null, limit, offset, token, cancellationToken);
        if (page?.Transactions is not { } rows || rows.Length > limit
            || (page.HasMore && (rows.Length == 0 || offset > int.MaxValue - rows.Length)))
            throw InvalidPage();

        cancellationToken.ThrowIfCancellationRequested();
        var results = new List<Dictionary<string, object?>>(rows.Length);
        foreach (var row in rows)
        {
            if (row is null || row.ManualAccountId != manualId || row.PlaidAccountId != plaidId
                || row.IsPending || row.IsGroupParent || row.IsSplitParent || row.Date < start || row.Date > end
                || (uncategorizedOnly && row.CategoryId is not null)
                || row.Payee is null || row.Currency is not { Length: 3 } || !row.Currency.All(char.IsAsciiLetterLower)
                || !decimal.TryParse(row.Amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out _))
                throw InvalidPage();

            var item = new Dictionary<string, object?> { ["date"] = row.Date };
            if (account.Amount)
            {
                item["amount"] = row.Amount;
                item["currency"] = row.Currency;
            }
            if (account.Payee) item["payee"] = row.Payee;
            if (account.Category) item["category_id"] = row.CategoryId;
            results.Add(item);
        }

        return new(results, page.HasMore ? offset + rows.Length : null);
    }

    private static bool ParseDate(string value, out DateOnly date) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static QueryException InvalidPage() => new("Invalid upstream response.");
}

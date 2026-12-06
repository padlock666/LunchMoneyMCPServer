using Refit;

namespace LunchMoney.Api;

public interface ILunchMoneyApi
{
    [Get("/v2/me")]
    Task<BudgetIdentity> GetIdentityAsync([Property(ReadOnlyApiHandler.TokenKey)] string token, CancellationToken cancellationToken);

    [Get("/v2/transactions?is_pending=false&include_group_children=true&include_split_parents=false&include_children=false&include_files=false&include_metadata=false")]
    Task<WirePage> GetTransactionsAsync(
        [AliasAs("start_date")] string startDate,
        [AliasAs("end_date")] string endDate,
        [AliasAs("manual_account_id")] int? manualAccountId,
        [AliasAs("plaid_account_id")] int? plaidAccountId,
        [AliasAs("category_id")] int? categoryId,
        int limit, int offset, [Property(ReadOnlyApiHandler.TokenKey)] string token, CancellationToken cancellationToken);
}

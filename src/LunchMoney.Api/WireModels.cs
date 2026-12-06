using System.Text.Json.Serialization;

namespace LunchMoney.Api;

public sealed record BudgetIdentity([property: JsonPropertyName("account_id"), JsonRequired] long AccountId);

public sealed record WirePage(
    [property: JsonRequired] WireTransaction[] Transactions,
    [property: JsonPropertyName("has_more"), JsonRequired] bool HasMore);

public sealed class WireTransaction
{
    public required DateOnly Date { get; init; }
    public required string Amount { get; init; }
    public required string Currency { get; init; }
    public required string Payee { get; init; }

    [JsonPropertyName("category_id")]
    public required int? CategoryId { get; init; }

    [JsonPropertyName("manual_account_id")]
    public required int? ManualAccountId { get; init; }

    [JsonPropertyName("plaid_account_id")]
    public required int? PlaidAccountId { get; init; }

    [JsonPropertyName("is_pending")]
    public required bool IsPending { get; init; }

    [JsonPropertyName("is_group_parent")]
    public required bool IsGroupParent { get; init; }

    [JsonPropertyName("is_split_parent")]
    public bool IsSplitParent { get; init; }
}

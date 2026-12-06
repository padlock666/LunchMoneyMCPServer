using System.Text.Json;
using System.Text.Json.Serialization;

namespace LunchMoney.Core;

public static class ProfileFile
{
    private sealed record Document(string Name, long BudgetId, Account[] Accounts);
    private sealed record Account(string Alias, string Type, int Id, string[] Fields);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };

    public static AccessProfile Load(Stream input)
    {
        var document = JsonSerializer.Deserialize<Document>(input, Options);
        if (document is null || !ValidName(document.Name) || document.BudgetId <= 0)
            throw Invalid();

        var aliases = new HashSet<string>(StringComparer.Ordinal);
        var ids = new HashSet<(AccountType, int)>();
        var accounts = new List<SharedAccount>();
        foreach (var account in document.Accounts)
        {
            if (account is null || !ValidName(account.Alias) || !aliases.Add(account.Alias) || account.Id <= 0)
                throw Invalid();
            var type = account.Type switch
            {
                "manual" => AccountType.Manual,
                "plaid" => AccountType.Plaid,
                _ => throw Invalid()
            };
            var fields = account.Fields.ToHashSet(StringComparer.Ordinal);
            if (!ids.Add((type, account.Id)) || fields.Count != account.Fields.Length
                || !fields.IsSubsetOf(["amount", "payee", "category_id"]))
                throw Invalid();
            accounts.Add(new(account.Alias, type, account.Id, fields.Contains("amount"),
                fields.Contains("payee"), fields.Contains("category_id")));
        }
        return new(document.BudgetId, accounts.AsReadOnly(), document.Name);
    }

    private static bool ValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 128 && !name.Any(char.IsControl);

    private static JsonException Invalid() => new("Invalid access profile.");
}

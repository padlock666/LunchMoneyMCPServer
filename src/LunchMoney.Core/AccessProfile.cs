namespace LunchMoney.Core;

public enum AccountType { Manual, Plaid }

public sealed record SharedAccount(string Alias, AccountType Type, int Id, bool Amount, bool Payee, bool Category)
{
    public string[] Fields
    {
        get
        {
            var fields = new List<string> { "date" };
            if (Amount) fields.AddRange(["amount", "currency"]);
            if (Payee) fields.Add("payee");
            if (Category) fields.Add("category_id");
            return fields.ToArray();
        }
    }
}

public sealed record AccessProfile(long BudgetId, IReadOnlyList<SharedAccount> Accounts, string Name);

# Configuration

Build with the .NET 10 SDK. On Linux, the test suite uses libsecret, GNOME Keyring, D-Bus, `gdbus`, and `secret-tool`. It starts a disposable keyring and uses a fake Lunch Money API.

```sh
dotnet build -c Release
dotnet test -c Release --no-build
```

## Access profile

Install `profile.json` beside `LunchMoney.Mcp.dll`. Restart the server after editing it. Replace the sample IDs with the budget's `/me.account_id` and the shared financial account's ID.

```json
{
  "name": "household",
  "budget_id": 123,
  "accounts": [
    { "alias": "groceries", "type": "manual", "id": 42, "fields": ["amount", "category_id"] }
  ]
}
```

Use `manual` or `plaid` for the account type. Every shared account exposes dates. The optional fields are `amount` (includes currency), `payee`, and `category_id`. An empty fields list shares dates only.

## Credential

In the dedicated service identity's local D-Bus session, unlock its keyring and enter the token at the prompt. The profile attribute must match the name in the file.

```sh
secret-tool store --label='Lunch Money' application lunchmoney-mcp profile household
```

The server requires exactly one matching, unlocked item. Each transaction query retrieves the current token and checks its budget. Changing the stored token takes effect on the next query.

## Launch

The server runs as `dotnet /absolute/install/path/LunchMoney.Mcp.dll` over stdio. Personal-budget deployment requires the protected service identity, installation directory, and fixed launcher described in the [design](DESIGN.md). Launcher and isolation verification are scheduled for phase 3.

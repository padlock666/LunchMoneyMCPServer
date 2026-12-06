# Usage

After [configuring the server](CONFIGURATION.md), call `list_accounts` to see the shared account aliases and permitted fields.

For a profile sharing an account as `groceries`, this `list_transactions` query returns one transaction per page. Use dates from your budget.

```json
{
  "account": "groceries",
  "start_date": "2026-01-01",
  "end_date": "2026-01-31",
  "limit": 1
}
```

For the next page, repeat the call with `offset` set to the returned `next_offset`. A null `next_offset` marks the final page.

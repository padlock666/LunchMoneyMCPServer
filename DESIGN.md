# Lunch Money MCP server design

The first release lets Codex list transactions in explicitly shared financial accounts. Codex can summarize the returned rows. The server exposes two read-only tools and keeps no local transaction database.

## Components

| Project | Responsibility |
| --- | --- |
| `LunchMoney.Mcp` | .NET 10 console host using the official C# MCP SDK and `WithStdioServerTransport()`. Register tools explicitly. Reserve stdout for MCP and send sanitized diagnostics to stderr. [SDK](https://github.com/modelcontextprotocol/csharp-sdk) |
| `LunchMoney.Core` | Validate the access profile, authorize queries, and project API records into tool results. |
| `LunchMoney.Api` | Typed Refit methods for `GET /me` and `GET /transactions`. An HTTP handler permits only these method/path pairs at `https://api.lunchmoney.dev/v2`, attaches the bearer token, and disables redirects on the underlying transport. [API contract](lunch-money-api-v2.json) |
| `Linux.SecretService` | Independently designed .NET library for cancellable credential lookup through libsecret. Keep it in this solution with no MCP or Lunch Money dependencies so another application can reuse it. |

## Access profile and Linux deployment

One process serves one operator-installed profile. It names the expected budget ID and maps local aliases to account type (`manual` or `plaid`), positive account ID, and permitted fields. For example, `groceries` could share dates and amounts for manual account 42. Plaid account 42 is a different account. Reject invalid profiles, unknown fields, and duplicate aliases or account mappings at startup. Restart to apply policy changes.

Run the server under a dedicated unprivileged Linux identity with its own local D-Bus session and keyring. Give Codex permission to launch one operator-installed command as that identity over stdio. The launcher accepts no arguments and fixes the executable, profile, working directory, and environment. Codex must lack access to the service keyring, bus, and process memory, and lack write access to the installed code, policy, and their parent directories. The OS administrator and deployment operator are trusted.

## MCP tools

| Tool | Contract |
| --- | --- |
| `list_accounts()` | Return configured aliases and the field names each one grants. This reads local policy and works with the keyring locked. |
| `list_transactions(account, start_date, end_date, uncategorized_only=false, limit=50, offset=0)` | Require one alias and inclusive YYYY-MM-DD dates spanning at most 366 days. Accept limits 1–100 and a nonnegative offset. Return `transactions` and a nullable `next_offset`. |

Sharing an account grants transaction existence and dates. Optional fields are `amount` (always paired with currency), `payee`, and `category_id`. Omit ungranted fields. Require the category grant to filter for uncategorized transactions because even a match count reveals category information. Preserve original decimal amount strings and currency codes. Positive amounts are debits. Treat payee text as untrusted data.

## Transaction read path

1. Validate inputs and resolve the alias before credential or network access. Unknown aliases receive a uniform error. Tool discovery also runs without credentials.
2. Retrieve one token for the call. Use that same token for both GETs. Verify that `/me.account_id` matches the configured budget before fetching transactions. Keep the identity response internal.
3. Query `/transactions` with the matching `manual_account_id` or `plaid_account_id`, dates, limit, and offset. For uncategorized reads send `category_id=0`. Request posted rows only with `is_pending=false`. Enable `include_group_children` to retrieve individual grouped purchases belonging to this account. Disable split parents, nested children, files, and metadata.
4. Validate the whole page before emitting it. Each row must match the typed account exclusively, dates, posting state, and category filter. Reject group and split parents. This excludes unassigned cash and prevents a mixed-account group total from disclosing another account. Return split parts individually. Project only granted fields, dropping nested data and parent IDs. A malformed or out-of-scope page yields a generic error.
5. If upstream `has_more` is true, advance by the number of rows received. Reject an empty nonfinal page or overflowing offset. Otherwise return a null `next_offset`. Concurrent ledger edits can shift rows across offset-based pages.

## Credential handling and failures

The operator provisions a token under fixed application and profile attributes in the service keyring. Search with libsecret's `SECRET_SEARCH_ALL` flag and no unlock flag. Require exactly one match, verify it is unlocked, then load its secret. Missing, duplicate, or locked items and unavailable session buses fail the call. Provisioning and unlocking happen outside MCP. Forward cancellation to GLib, release native allocations, and retain the bearer value only for the current call. [GNOME item search](https://gnome.pages.gitlab.gnome.org/libsecret/method.Service.search.html) · [Secret loading](https://gnome.pages.gitlab.gnome.org/libsecret/method.Item.load_secret.html)

Apply one 30-second deadline across lookup and HTTPS calls. Bound upstream response size before deserialization. Return sanitized errors and a validated retry delay on HTTP 429 when available. Exclude credentials, query strings, upstream bodies, and financial records from diagnostics. Any future write requires a separate design for human approval of the exact change.

## Acceptance tests

- Use Shouldly with a fake HTTP handler and a two-account budget. Changing the excluded account leaves rows and pagination unchanged. Cover overlapping manual/Plaid IDs, mixed-account groups, splits, forbidden fields and filters, and an unexpected foreign row.
- Assert the exact outbound requests. An invalid alias makes zero requests, a budget mismatch stops after `/me`, and every workflow uses only the allowed GET routes.
- Launch the published host over stdio. Verify discovery, multi-page results, cancellation, and redaction. Test locked, missing, duplicate, and rotated tokens on a disposable private Secret Service bus.
- Before using a personal budget, verify the deployed Codex identity can launch the approved profile and cannot reach the service bus, change the executable or policy, or supply an alternate command.

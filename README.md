# Lunch Money MCP Server

A Linux stdio MCP server for Codex. The current build serves synthetic data through an in-memory Lunch Money v2 backend. It requires the .NET 10 SDK.

```sh
dotnet build -c Release
dotnet test -c Release --no-build
```

For a local MCP client, use `dotnet` as the command and the absolute path to `src/LunchMoney.Mcp/bin/Release/net10.0/LunchMoney.Mcp.dll` as its argument. Call `list_accounts`, then `list_transactions` for account `groceries` from `2026-01-01` to `2026-01-31`. Set `limit` to 1 to exercise pagination.

- [Server design and tool contracts](design.md)
- [Implementation plan](PLAN.md)
- [Project instructions and technology stack](AGENTS.md)
- [Local API contract](lunch-money-api-v2.json) · [Lunch Money v2 reference](https://developers.lunchmoney.app/v2/docs)

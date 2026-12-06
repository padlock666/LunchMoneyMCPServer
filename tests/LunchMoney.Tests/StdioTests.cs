using System.Text.Json;
using LunchMoney.TestHost;
using ModelContextProtocol.Client;
using Shouldly;
using Xunit;

namespace LunchMoney.Tests;

public sealed class StdioTests
{
    [Fact]
    public async Task Cancelling_a_stdio_call_reaches_HTTP_and_keeps_the_session_usable()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new StdioClientTransport(new()
        {
            Command = "dotnet",
            Arguments = [typeof(FixtureHost).Assembly.Location, "hold-transaction"],
            StandardErrorLines = line =>
            {
                if (line == "fixture-read-started") started.TrySetResult();
                if (line == "fixture-read-cancelled") cancelled.TrySetResult();
            }
        });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: deadline.Token);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        var call = client.CallToolAsync("list_transactions", new Dictionary<string, object?>
        {
            ["account"] = "groceries", ["start_date"] = "2026-01-01", ["end_date"] = "2026-01-31"
        }, cancellationToken: request.Token).AsTask();
        await started.Task.WaitAsync(deadline.Token);
        request.Cancel();
        await Should.ThrowAsync<OperationCanceledException>(() => call);
        await cancelled.Task.WaitAsync(deadline.Token);
        var accounts = await client.CallToolAsync("list_accounts", cancellationToken: deadline.Token);
        accounts.IsError.ShouldNotBe(true);
    }

    [Fact]
    public async Task Discovers_tools_and_queries_synthetic_transactions_across_pages()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var transport = new StdioClientTransport(new()
        {
            Command = "dotnet",
            Arguments = [typeof(FixtureHost).Assembly.Location]
        });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
        var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
        tools.Select(t => t.Name).Order().ShouldBe(["list_accounts", "list_transactions"]);
        var accounts = await client.CallToolAsync("list_accounts", cancellationToken: timeout.Token);
        var shared = accounts.StructuredContent!.Value.GetProperty("accounts").EnumerateArray().Single();
        shared.GetProperty("alias").GetString().ShouldBe("groceries");
        shared.GetProperty("fields").EnumerateArray().Select(f => f.GetString())
            .ShouldBe(["date", "amount", "currency", "category_id"]);

        var args = new Dictionary<string, object?>
        {
            ["account"] = "groceries", ["start_date"] = "2026-01-01", ["end_date"] = "2026-01-31", ["limit"] = 1
        };
        async Task<JsonElement> Query()
        {
            var result = await client.CallToolAsync("list_transactions", args, cancellationToken: timeout.Token);
            result.IsError.ShouldNotBe(true);
            return result.StructuredContent!.Value;
        }

        var first = await Query();
        var row = first.GetProperty("transactions").EnumerateArray().Single();
        row.EnumerateObject().Select(p => p.Name).Order().ShouldBe(["amount", "category_id", "currency", "date"]);
        row.GetProperty("date").GetString().ShouldBe("2026-01-03");
        row.GetProperty("amount").GetString().ShouldBe("12.5000");
        row.GetProperty("currency").GetString().ShouldBe("eur");
        row.GetProperty("category_id").ValueKind.ShouldBe(JsonValueKind.Null);

        var nextOffset = first.GetProperty("next_offset").GetInt32();
        nextOffset.ShouldBe(1);
        args["offset"] = nextOffset;
        var second = await Query();
        second.GetProperty("transactions")[0].GetProperty("amount").GetString().ShouldBe("7.2500");
        second.GetProperty("next_offset").ValueKind.ShouldBe(JsonValueKind.Null);

        args["offset"] = 0;
        args["uncategorized_only"] = true;
        var filtered = await Query();
        filtered.GetProperty("transactions").GetArrayLength().ShouldBe(1);
        filtered.GetProperty("next_offset").ValueKind.ShouldBe(JsonValueKind.Null);

        args["account"] = "unshared";
        var denied = await client.CallToolAsync("list_transactions", args, cancellationToken: timeout.Token);
        denied.IsError.ShouldBe(true);
        denied.StructuredContent.ShouldBeNull();
    }
}

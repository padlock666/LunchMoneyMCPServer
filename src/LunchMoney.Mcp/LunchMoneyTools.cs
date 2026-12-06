using System.ComponentModel;
using System.Net;
using Linux.SecretService;
using Refit;
using LunchMoney.Core;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace LunchMoney.Mcp;

[McpServerToolType]
public sealed class LunchMoneyTools(TransactionReader reader)
{
    [McpServerTool(Name = "list_accounts", ReadOnly = true, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("List shared account aliases and the transaction fields each one permits.")]
    public AccountList ListAccounts() => reader.ListAccounts();

    [McpServerTool(Name = "list_transactions", ReadOnly = true, Destructive = false, UseStructuredContent = true)]
    [Description("List posted transactions for one shared account in an inclusive date range of up to 366 days. " +
        "Amounts are original-currency decimal strings, positive for debits. Continue with next_offset until null.")]
    public async Task<TransactionPage> ListTransactions(
        [Description("Alias from list_accounts.")] string account,
        [Description("Inclusive start in YYYY-MM-DD format.")] string start_date,
        [Description("Inclusive end in YYYY-MM-DD format.")] string end_date,
        [Description("Only transactions without a category. Requires category_id permission.")] bool uncategorized_only = false,
        [Description("Maximum rows per page, from 1 to 100.")] int limit = 50,
        [Description("Number of matching rows to skip.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            return await reader.ReadAsync(account, start_date, end_date, uncategorized_only, limit, offset, timeout.Token);
        }
        catch (QueryException ex)
        {
            throw new McpException(ex.Message);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            throw new McpException("Request timed out.");
        }
        catch (SecretUnavailableException)
        {
            throw new McpException("Credential unavailable.");
        }
        catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retry = ex.Headers?.RetryAfter;
            var delay = retry?.Delta ?? retry?.Date - DateTimeOffset.UtcNow;
            var message = delay?.TotalSeconds is >= 0 and <= int.MaxValue
                ? $"Rate limited. Retry after {(int)Math.Ceiling(delay.Value.TotalSeconds)} seconds."
                : "Rate limited.";
            throw new McpException(message);
        }
        catch (Exception)
        {
            // HTTP, native and deserialization exceptions can include private upstream data.
            throw new McpException("Upstream request failed.");
        }
    }
}

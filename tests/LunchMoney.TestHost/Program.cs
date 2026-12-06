using LunchMoney.Core;
using LunchMoney.Mcp;
using LunchMoney.TestHost;

if (args is ["cancel-lookup"])
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
    try { await KeyringToken.ReadAsync("test", deadline.Token); }
    catch (OperationCanceledException) when (deadline.IsCancellationRequested) { return; }
    throw new InvalidOperationException("Expected native cancellation.");
}

var profile = new AccessProfile(DemoBackend.BudgetId,
    [new("groceries", AccountType.Manual, 42, Amount: true, Payee: false, Category: true)], "test");
ReadToken readToken = args is ["keyring"]
    ? token => KeyringToken.ReadAsync(profile.Name, token)
    : _ => Task.FromResult(DemoBackend.Token);
HttpMessageHandler backend = args is ["hold-transaction"] ? new HeldTransaction() : new DemoBackend();
await ServerHost.RunAsync(profile, readToken, backend);

namespace LunchMoney.TestHost
{
    public static class FixtureHost;

    internal sealed class HeldTransaction() : DelegatingHandler(new DemoBackend())
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath == "/v2/transactions")
            {
                Console.Error.WriteLine("fixture-read-started");
                using var observed = token.Register(() => Console.Error.WriteLine("fixture-read-cancelled"));
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            return await base.SendAsync(request, token);
        }
    }
}

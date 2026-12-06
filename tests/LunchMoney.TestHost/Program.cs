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
await ServerHost.RunAsync(profile, readToken, new DemoBackend());

namespace LunchMoney.TestHost
{
    public static class FixtureHost;
}

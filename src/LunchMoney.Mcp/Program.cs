using LunchMoney.Api;
using LunchMoney.Core;
using LunchMoney.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
builder.Logging.ClearProviders();

// Milestone one runs exclusively against synthetic data. This handler never opens a socket.
using var http = new HttpClient(new DemoBackend()) { BaseAddress = new Uri("https://api.lunchmoney.dev") };
http.DefaultRequestHeaders.Authorization = new("Bearer", DemoBackend.Token);
builder.Services.AddSingleton(LunchMoneyClient.Create(http));
builder.Services.AddSingleton(new AccessProfile(DemoBackend.BudgetId,
    [new("groceries", AccountType.Manual, 42, Amount: true, Payee: false, Category: true)]));
builder.Services.AddSingleton<TransactionReader>();
builder.Services.AddMcpServer(options => options.ServerInstructions =
    "This development server returns synthetic demonstration data only.")
    .WithStdioServerTransport()
    .WithTools<LunchMoneyTools>();

using var host = builder.Build();
await host.RunAsync();

using LunchMoney.Api;
using LunchMoney.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LunchMoney.Mcp;

public static class ServerHost
{
    public static async Task RunAsync(AccessProfile profile, ReadToken readToken, HttpMessageHandler transport)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        using var http = new HttpClient(new ReadOnlyApiHandler(transport))
        {
            BaseAddress = new Uri("https://api.lunchmoney.dev"),
            Timeout = Timeout.InfiniteTimeSpan
        };
        builder.Services.AddSingleton(LunchMoneyClient.Create(http));
        builder.Services.AddSingleton(profile);
        builder.Services.AddSingleton(readToken);
        builder.Services.AddSingleton<TransactionReader>();
        builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<LunchMoneyTools>();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.None);
        using var host = builder.Build();
        await host.RunAsync();
    }
}

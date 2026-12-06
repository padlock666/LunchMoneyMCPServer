using System.Text.Json.Serialization;
using Refit;

namespace LunchMoney.Api;

public static class LunchMoneyClient
{
    public static ILunchMoneyApi Create(HttpClient http) =>
        RestService.ForGenerated<ILunchMoneyApi>(http, WireJson.Default);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(BudgetIdentity))]
[JsonSerializable(typeof(WirePage))]
internal partial class WireJson : JsonSerializerContext;

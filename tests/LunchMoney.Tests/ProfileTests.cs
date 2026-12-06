using System.Text;
using System.Text.Json;
using LunchMoney.Core;
using Shouldly;
using Xunit;

namespace LunchMoney.Tests;

public sealed class ProfileTests
{
    private const string Account = """{"alias":"a","type":"manual","id":42,"fields":["amount"]}""";
    private const string Profile = """{"name":"household","budget_id":7,"accounts":[ACCOUNT]}""";

    [Fact]
    public void Same_numeric_id_in_different_account_types_has_independent_permissions()
    {
        var other = """{"alias":"b","type":"plaid","id":42,"fields":[]}""";
        var profile = Load(Profile.Replace("ACCOUNT", Account + "," + other));
        profile.Name.ShouldBe("household");
        profile.BudgetId.ShouldBe(7);
        profile.Accounts[0].Fields.ShouldBe(["date", "amount", "currency"]);
        profile.Accounts[1].Fields.ShouldBe(["date"]);
    }

    [Theory]
    [InlineData("\"name\":\"household\",", "")]
    [InlineData("\"budget_id\":7", "\"budget_id\":0")]
    [InlineData("\"budget_id\":7", "\"budget_id\":7,\"budget_id\":8")]
    [InlineData("\"fields\":[\"amount\"]", "\"fields\":[\"amount\",\"amount\"]")]
    [InlineData("\"fields\":[\"amount\"]", "\"fields\":[\"notes\"]")]
    [InlineData("\"fields\":[\"amount\"]", "\"fields\":[null]")]
    [InlineData("\"fields\":[\"amount\"]", "\"fields\":[],\"payee\":true")]
    [InlineData("\"type\":\"manual\"", "\"type\":\"other\"")]
    [InlineData("\"id\":42", "\"id\":0")]
    [InlineData("\"alias\":\"a\"", "\"alias\":\"\"")]
    [InlineData("\"name\":\"household\"", "\"name\":null")]
    [InlineData("\"amount\"", "\"currency\"")]
    public void Invalid_profiles_fail_as_a_whole(string original, string replacement)
    {
        var json = Profile.Replace("ACCOUNT", Account).Replace(original, replacement);
        Should.Throw<JsonException>(() => Load(json));
    }

    [Theory]
    [InlineData("a", "plaid")]
    [InlineData("b", "manual")]
    public void Rejects_duplicate_alias_or_typed_account(string alias, string type)
    {
        var other = Account.Replace("\"a\"", $"\"{alias}\"").Replace("manual", type);
        Should.Throw<JsonException>(() => Load(Profile.Replace("ACCOUNT", Account + "," + other)));
    }

    private static AccessProfile Load(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return ProfileFile.Load(stream);
    }
}

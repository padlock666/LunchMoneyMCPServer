using System.Text.Json;
using LunchMoney.Core;
using LunchMoney.Mcp;

if (args.Length != 0)
{
    Console.Error.WriteLine("The server takes no arguments.");
    return 2;
}

AccessProfile profile;
try
{
    using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "profile.json"));
    profile = ProfileFile.Load(file);
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
{
    Console.Error.WriteLine("Access profile unavailable or invalid.");
    return 2;
}

await ServerHost.RunAsync(profile, token => KeyringToken.ReadAsync(profile.Name, token),
    new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });
return 0;

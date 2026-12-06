using System.Security.Cryptography;
using System.Text;
using Linux.SecretService;

namespace LunchMoney.Mcp;

public static class KeyringToken
{
    public static async Task<string> ReadAsync(string profile, CancellationToken cancellationToken)
    {
        var bytes = await SecretLookup.ReadAsync("lunchmoney-mcp", profile, cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!bytes.All(b => char.IsAsciiLetterOrDigit((char)b) || "-._~+/=".Contains((char)b)))
                throw new SecretUnavailableException();
            return Encoding.ASCII.GetString(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}

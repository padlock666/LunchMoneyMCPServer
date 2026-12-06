using System.Net;
using System.Net.Http.Headers;

namespace LunchMoney.Api;

public sealed class ReadOnlyApiHandler(HttpMessageHandler transport) : DelegatingHandler(transport)
{
    internal const string TokenKey = "LunchMoney.Bearer";
    private const int MaxBodyBytes = 2 * 1024 * 1024;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri;
        if (request.Method != HttpMethod.Get || uri?.GetLeftPart(UriPartial.Authority) != "https://api.lunchmoney.dev"
            || uri.AbsolutePath is not ("/v2/me" or "/v2/transactions") || request.Headers.Host is not null)
            throw new HttpRequestException("API route unavailable.");

        if (!request.Options.TryGetValue(new HttpRequestOptionsKey<string>(TokenKey), out var token))
            throw new HttpRequestException("Credential unavailable.");

        ((IDictionary<string, object?>)request.Options).Remove(TokenKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            try
            {
                if (response.StatusCode != HttpStatusCode.OK)
                {
                    // Only status and a parsed rate limit can cross the API boundary.
                    var error = new HttpResponseMessage(response.IsSuccessStatusCode ? HttpStatusCode.BadGateway : response.StatusCode)
                    {
                        RequestMessage = request
                    };
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                        error.Headers.RetryAfter = response.Headers.RetryAfter;
                    response.Dispose();
                    return error;
                }
                await response.Content.LoadIntoBufferAsync(MaxBodyBytes, cancellationToken);
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }
        finally
        {
            request.Headers.Authorization = null;
        }
    }
}

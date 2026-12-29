using System.Net;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Infrastructure.Secrets;

/// <summary>Drops the remembered keychain answers when a service answers 401, so the next request reads the token from the store again (it may have been replaced outside this process).</summary>
/// <param name="secrets">The resolver that remembers.</param>
/// <param name="inner">Sends the request.</param>
internal sealed class TokenRefusalHandler(ISecretPointers secrets, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            secrets.Forget();
        }

        return response;
    }
}

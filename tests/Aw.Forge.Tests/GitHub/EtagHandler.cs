using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Aw.Forge.Tests.GitHub;

/// <summary>Puts GitHub's ETag rules in front of a scripted server: a good GET carries an ETag of its body, and a request that names that ETag gets a 304 with no body and no Link header, which GitHub does not count.</summary>
internal sealed class EtagHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly List<(string PathAndQuery, bool Conditional, HttpStatusCode Status)> _answers = [];

    /// <summary>Every answer, in order: the address, whether the request named an ETag, and the status sent.</summary>
    internal IReadOnlyList<(string PathAndQuery, bool Conditional, HttpStatusCode Status)> Answers => _answers;

    /// <summary>The requests GitHub counts against the hourly limit: all but the 304s.</summary>
    internal int Counted => _answers.Count(static a => a.Status != HttpStatusCode.NotModified);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (request.Method == HttpMethod.Get && response.IsSuccessStatusCode)
        {
            var tag = new EntityTagHeaderValue($"\"{Convert.ToHexStringLower(SHA256.HashData(await response.Content.ReadAsByteArrayAsync(cancellationToken)))}\"", isWeak: true);
            response.Headers.ETag = tag;
            if (request.Headers.IfNoneMatch.Contains(tag))
            {
                response.Dispose();
                response = new HttpResponseMessage(HttpStatusCode.NotModified);
            }
        }

        _answers.Add((request.RequestUri!.PathAndQuery, request.Headers.IfNoneMatch.Count > 0, response.StatusCode));
        return response;
    }
}

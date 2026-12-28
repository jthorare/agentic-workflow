using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The handler's conditional answers (<see cref="FakeSindriHandler"/>, continued).</summary>
internal sealed partial class FakeSindriHandler
{
    // As Sindri tags the needs-you list (#2789): the same body, asked with its tag, answers 304 and nothing else.
    private static HttpResponseMessage Tagged(HttpRequestMessage request, RouteAnswer answer)
    {
        if (!answer.IsSuccess)
        {
            return Answer(answer);
        }

        var tag = "\"" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(answer.Body))) + "\"";
        var response = string.Equals(Header(request, "If-None-Match"), tag, StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.NotModified) : Answer(answer);
        _ = response.Headers.TryAddWithoutValidation("ETag", tag);
        return response;
    }
}

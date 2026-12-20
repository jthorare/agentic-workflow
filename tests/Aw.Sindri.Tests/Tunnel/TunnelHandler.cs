using System.Net;
using System.Text;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The far end of a tunnel as an HTTP handler: notes each request (body read at once, since the caller disposes it) and answers with a fixed status and body, or throws.</summary>
internal sealed class TunnelHandler(HttpStatusCode status, string body, Exception? failure = null) : HttpMessageHandler
{
    internal List<SeenRequest> Seen { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var text = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = string.Join('\n', request.Headers.Select(static h => $"{h.Key}: {string.Join(',', h.Value)}"));
        Seen.Add(new SeenRequest(request.Method.Method, request.RequestUri?.ToString() ?? string.Empty, headers, text));
        return failure is null ? new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") } : throw failure;
    }
}

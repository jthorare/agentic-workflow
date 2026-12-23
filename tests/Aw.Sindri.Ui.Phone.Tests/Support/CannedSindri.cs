using System.Net;
using System.Text;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Sindri's answers by "METHOD path", and every call that was made. A route with no answer drops the connection.</summary>
internal sealed class CannedSindri : HttpMessageHandler
{
    private readonly Dictionary<string, (HttpStatusCode Status, string Body)> _answers = new(StringComparer.Ordinal);

    private readonly Dictionary<string, TaskCompletionSource> _holds = new(StringComparer.Ordinal);

    /// <summary>Every route answers that the caller is not known, as it does for a removed phone.</summary>
    internal bool Refuses { get; set; }

    internal List<string> Calls { get; } = [];

    internal List<string> Tokens { get; } = [];

    /// <summary>Holds the next call of a route until the returned source is set.</summary>
    internal TaskCompletionSource Hold(string route) => _holds[route] = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void On(string route, string body, HttpStatusCode status = HttpStatusCode.OK) => _answers[route] = (status, body);

    internal void Drop(string route) => _ = _answers.Remove(route);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var route = request.Method.Method + " " + request.RequestUri!.AbsolutePath;
        Calls.Add(route);
        Tokens.AddRange(request.Headers.TryGetValues("X-Sindri-Token", out var sent) ? sent : []);
        // A held call answers what was there when it was made.
        var there = _answers.TryGetValue(route, out var answer);
        if (_holds.Remove(route, out var hold))
        {
            await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (Refuses)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        return there
            ? new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") }
            : throw new HttpRequestException("the connection dropped");
    }
}

using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Sindri's answers by "METHOD path", and every call that was made. A route with no answer drops the connection.</summary>
internal sealed class CannedSindri : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, (HttpStatusCode Status, string Body)> _answers = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, TaskCompletionSource> _holds = new(StringComparer.Ordinal);

    /// <summary>Every route answers that the caller is not known, as it does for a removed phone.</summary>
    internal bool Refuses { get; set; }

    internal CallLog Calls { get; } = [];

    internal CallLog Tokens { get; } = [];

    /// <summary>The query of each call that had one.</summary>
    internal CallLog Queries { get; } = [];

    internal CallLog Bodies { get; } = [];

    /// <summary>Each view read that waits for an event, as "route sequence". Held calls that are let go together write it from several threads.</summary>
    internal CallLog Waited { get; } = [];

    /// <summary>A route whose views never reach an event: a read that waits for one is refused as Sindri refuses it.</summary>
    internal HashSet<string> Behind { get; } = new(StringComparer.Ordinal);

    /// <summary>What each POST carried.</summary>
    internal CallLog Sent { get; } = [];

    /// <summary>A route whose answer is never finished, as an event stream that stays open after what it has said.</summary>
    internal HashSet<string> Open { get; } = new(StringComparer.Ordinal);

    /// <summary>A route's ETag: asked again with it, the route answers 304 and nothing else, as Sindri does (#2789).</summary>
    internal Dictionary<string, string> Tags { get; } = new(StringComparer.Ordinal);

    /// <summary>Holds the next call of a route until the returned source is set.</summary>
    internal TaskCompletionSource Hold(string route) => _holds[route] = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void On(string route, string body, HttpStatusCode status = HttpStatusCode.OK) => _answers[route] = (status, body);

    internal void Drop(string route) => _ = _answers.TryRemove(route, out _);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var route = request.Method.Method + " " + request.RequestUri!.AbsolutePath;
        Calls.Add(route);
        if (request.RequestUri.Query.Length > 0)
        {
            Queries.Add(request.RequestUri.Query);
        }

        await Note(request, cancellationToken).ConfigureAwait(false);

        // A held call answers what was there when it was made.
        var there = _answers.TryGetValue(route, out var answer);
        if (_holds.TryRemove(route, out var hold))
        {
            await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        if (Refuses)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        if (IsBehind(request, route))
        {
            return new HttpResponseMessage(HttpStatusCode.Conflict)
            {
                Content = new StringContent("""{"title":"SND-API-011","detail":"the views are behind"}""", Encoding.UTF8, "application/problem+json"),
            };
        }

        return there
            ? Tagged(request, route, new HttpResponseMessage(answer.Status)
            {
                Content = Open.Contains(route) ? new StreamContent(new Unfinished(Encoding.UTF8.GetBytes(answer.Body))) : new StringContent(answer.Body, Encoding.UTF8, "application/json"),
            })
            : throw new HttpRequestException("the connection dropped");
    }

    private async Task Note(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.TryGetValues("X-Sindri-Token", out var sent))
        {
            Tokens.Add(string.Concat(sent));
        }

        if (request.Content is { } content)
        {
            var body = await content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            Bodies.Add(body);
            if (request.Method == HttpMethod.Post)
            {
                Sent.Add(body);
            }
        }
    }

    private bool IsBehind(HttpRequestMessage request, string route)
    {
        if (!request.Headers.TryGetValues("X-Sindri-After", out var after))
        {
            return false;
        }

        Waited.Add($"{route} {string.Concat(after)}");
        return Behind.Contains(route);
    }

    private HttpResponseMessage Tagged(HttpRequestMessage request, string route, HttpResponseMessage answer)
    {
        if (!Tags.TryGetValue(route, out var tag))
        {
            return answer;
        }

        var unchanged = request.Headers.TryGetValues("If-None-Match", out var held) && held.Contains(tag, StringComparer.Ordinal);
        var tagged = unchanged ? new HttpResponseMessage(HttpStatusCode.NotModified) : answer;
        _ = tagged.Headers.TryAddWithoutValidation("ETag", tag);
        return tagged;
    }

    // Gives its bytes, then nothing more until the reader gives up.
    private sealed class Unfinished(byte[] said) : MemoryStream(said)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == Length)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken).ConfigureAwait(false);
            }

            return Read(buffer.Span);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}

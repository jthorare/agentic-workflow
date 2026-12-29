using Aw.Kernel;

namespace Aw.Forge.Infrastructure.GitHub;

internal sealed partial class GitHubApi
{
    // why: the client's own timeout ends with the headers once a body is read as a stream
    private static readonly TimeSpan _bodyTimeout = TimeSpan.FromSeconds(90);

    /// <summary>Reads a body as a stream, never whole into memory: a good answer goes to <paramref name="sink"/>, an error reads as any other.</summary>
    internal ValueTask<Result<GitHubReply>> CallStream(string host, string path, Func<Stream, CancellationToken, Task> sink, CancellationToken cancellationToken) =>
        Send(host, new Wire(HttpMethod.Get, Rest(host, path), Body: null, Raw: true, Sink: sink), cancellationToken);

    private static async ValueTask<Result<GitHubReply>> Drain(HttpResponseMessage response, Func<Stream, CancellationToken, Task> sink, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_bodyTimeout);
        var body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
        await using (body.ConfigureAwait(false))
        {
            await sink(body, limit.Token).ConfigureAwait(false);
        }

        return new GitHubReply((int)response.StatusCode, default, Next: null);
    }
}

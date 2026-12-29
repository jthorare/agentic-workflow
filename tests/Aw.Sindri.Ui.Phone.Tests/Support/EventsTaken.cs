using System.Net;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Sindri's event stream, which tells when the reader has taken all of it: every event it said was followed to its end, so every read it asked for is counted.</summary>
internal sealed class EventsTaken(CannedSindri sindri) : DelegatingHandler(sindri)
{
    private readonly HashSet<string> _open = sindri.Open;
    private int _ends;

    /// <summary>Gets how often a reader asked for more than an event stream says.</summary>
    internal int Ends => Volatile.Read(ref _ends);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var answer = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var path = request.RequestUri!.AbsolutePath;
        if (answer.StatusCode != HttpStatusCode.OK || !string.Equals(path, "/sindri/events", StringComparison.Ordinal))
        {
            return answer;
        }

        var stream = await answer.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var said = new byte[stream.Length];
        await stream.ReadExactlyAsync(said, cancellationToken).ConfigureAwait(false);
        answer.Content = new StreamContent(new Said(said, _open.Contains("GET " + path), () => Interlocked.Increment(ref _ends)));
        return answer;
    }

    // Gives its bytes and says when more is asked for. An open stream then says nothing until the reader gives up.
    private sealed class Said(byte[] bytes, bool open, Action end) : MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == Length)
            {
                end();
                if (open)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, cancellationToken).ConfigureAwait(false);
                }
            }

            return Read(buffer.Span);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}

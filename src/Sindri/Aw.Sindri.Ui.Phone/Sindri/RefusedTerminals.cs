using System.Net;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Sindri.Contracts.Errors;
using Aw.Sindri.Contracts.Json;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Sindri;

/// <summary>
/// A terminal's socket that finds out why a dial was refused. A refused upgrade gives only its status, so after a 503 the computer is asked once, on the
/// route that is open to all. Only "remote access is off" ends the view. A Sindri that just started can't read its data yet, or answers nothing: that is
/// dialled again.
/// </summary>
internal sealed class RefusedTerminals(ITerminalConnector socket, HttpClient sindri, TimeProvider clock) : ITerminalConnector
{
    private const int RefusedWith503 = 4503;
    private const int NotYet = 4017;
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(SindriContractsJson.Resolver);

    /// <inheritdoc />
    public async Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken)
    {
        var link = await socket.Connect(open, cancellationToken).ConfigureAwait(false);

        // why: before anything is read, only a refused dial has a code
        if (link?.CloseCode != RefusedWith503 || await SaysOff(open.Api, cancellationToken).ConfigureAwait(false))
        {
            return link;
        }

        await link.DisposeAsync().ConfigureAwait(false);
        return new ComesBack();
    }

    private async Task<bool> SaysOff(Uri api, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(_within, clock);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
        try
        {
            using var answer = await sindri.GetAsync(new Uri(api, SindriRoutes.AppReady), ends.Token).ConfigureAwait(false);
            var body = await answer.Content.ReadAsByteArrayAsync(ends.Token).ConfigureAwait(false);
            return answer.StatusCode == HttpStatusCode.ServiceUnavailable
                && AwJson.Deserialize<ProblemWire>(body, _json) is { IsSuccess: true } read
                && string.Equals(read.Value.Title, SindriErrorCodes.RemoteOff, StringComparison.Ordinal);
        }
        catch (Exception e) when ((e is HttpRequestException or IOException or OperationCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    // A dial that is answered like one that nothing answered: the stream pauses and dials again.
    private sealed class ComesBack : ITerminalLink
    {
        public int? CloseCode => NotYet;

        public IAsyncEnumerable<TerminalServerMessage> Read(CancellationToken cancellationToken) => AsyncEnumerable.Empty<TerminalServerMessage>();

        public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(false);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

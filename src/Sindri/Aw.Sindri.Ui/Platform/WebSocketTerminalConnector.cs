using System.Net;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Platform;

/// <summary>
/// The real connector: a <see cref="ClientWebSocket"/> to GET /sindri/sessions/{provider}/{id}/terminal. The human token goes in the first message (hello), never in the URL.
/// A refusal before the upgrade is read as its close code: 409 SND-AGENT-015 as 4015, 404 SND-AGENT-016 as 4016; any other failure is null (a drop).
/// A paired phone instead sends its credential as a header on the upgrade, where the remote port reads it; then 401 is 4401 and 503 is 4503.
/// </summary>
internal sealed class WebSocketTerminalConnector(IHumanTokenSource token, bool onUpgrade = false, TimeSpan? limit = null) : ITerminalConnector, ITerminalAttachments
{
    // why: one client for the app's life; a 20 MB file over a tunnel needs more than the 15 s a dial gets
    private static readonly HttpClient _files = new() { Timeout = TimeSpan.FromMinutes(2) };
    private static readonly HttpClient _forwardedFiles = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromMinutes(2) };

    // why: a forwarded port can take the call and never answer; past this it is a drop, not a wait without end
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(15);

    /// <inheritdoc />
    public async Task<ITerminalLink?> Connect(TerminalOpen open, CancellationToken cancellationToken)
    {
#pragma warning disable CA2000 // the Link returned owns the socket and disposes it; every path that returns no Link disposes it here
        var socket = new ClientWebSocket();
#pragma warning restore CA2000
        socket.Options.CollectHttpResponseDetails = true;
        try
        {
            return await Open(socket, open, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw;
        }
        catch (OperationCanceledException)
        {
            socket.Dispose();
            return null;
        }
        catch (WebSocketException)
        {
            var status = socket.HttpStatusCode;
            socket.Dispose();
            return onUpgrade ? RefusedDevice(status) ?? Refused(status) : Refused(status);
        }
        catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException)
        {
            socket.Dispose();
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<TerminalAttached> Keep(Uri api, string session, string name, byte[] bytes, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new UriBuilder(api) { Path = "/sindri/attachments" }.Uri);
            request.Headers.Add("X-Sindri-Caller", "human");
            request.Headers.Add("X-Sindri-Client", "ui");
            if (await token.Read(cancellationToken).ConfigureAwait(false) is { Length: > 0 } held)
            {
                request.Headers.Add("X-Sindri-Token", held);
            }

            request.Content = new ByteArrayContent(TerminalAttachmentMessages.Request(session, name, bytes)) { Headers = { ContentType = new("application/json") } };
            using var response = await (onUpgrade ? _forwardedFiles : _files).SendAsync(request, cancellationToken).ConfigureAwait(false);   // the credential goes to the forwarded port and nowhere else
            return TerminalAttachmentMessages.Answer(response.IsSuccessStatusCode, (int)response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new TerminalAttached(Path: null, "Sindri didn't answer. Nothing was sent.");
        }
    }

    private async Task<Link> Open(ClientWebSocket socket, TerminalOpen open, CancellationToken cancellationToken)
    {
        var (api, provider, id, cols, rows) = (open.Api, open.Provider, open.Id, open.Cols, open.Rows);
        var scheme = string.Equals(api.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
        var path = $"/sindri/sessions/{Uri.EscapeDataString(provider)}/{Uri.EscapeDataString(id)}/terminal";
        var held = await token.Read(cancellationToken).ConfigureAwait(false) ?? string.Empty;
        if (onUpgrade)
        {
            socket.Options.Proxy = null;   // the credential goes to the forwarded port and nowhere else
            socket.Options.SetRequestHeader("X-Sindri-Token", held);
        }

        await Dial(socket, new UriBuilder(api) { Scheme = scheme, Path = path }.Uri, cancellationToken).ConfigureAwait(false);
        var hello = TerminalSocketMessages.Hello(onUpgrade ? string.Empty : held, cols, rows);
        await socket.SendAsync(Encoding.UTF8.GetBytes(hello), WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
        return new Link(socket);
    }

    private async Task Dial(ClientWebSocket socket, Uri url, CancellationToken cancellationToken)
    {
        using var soon = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        soon.CancelAfter(limit ?? _limit);
        await socket.ConnectAsync(url, soon.Token).ConfigureAwait(false);
    }

    // Two of HttpStatusCode's codes have a close code; every other one is a drop.
    private static ClosedLink? Refused(HttpStatusCode status) =>
        status == HttpStatusCode.Conflict ? new ClosedLink(4015) : status == HttpStatusCode.NotFound ? new ClosedLink(4016) : null;

    private static ClosedLink? RefusedDevice(HttpStatusCode status) =>
        status == HttpStatusCode.Unauthorized ? new ClosedLink(4401) : status == HttpStatusCode.ServiceUnavailable ? new ClosedLink(4503) : null;

    private sealed class ClosedLink(int code) : ITerminalLink
    {
        public int? CloseCode { get; } = code;

        public IAsyncEnumerable<TerminalServerMessage> Read(CancellationToken cancellationToken) => AsyncEnumerable.Empty<TerminalServerMessage>();

        public Task<bool> Send(string json, CancellationToken cancellationToken) => Task.FromResult(false);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Link(ClientWebSocket socket) : ITerminalLink
    {
        private readonly SemaphoreSlim _sending = new(1, 1);

        public int? CloseCode { get; private set; }

        public string? CloseReason { get; private set; }

        public async IAsyncEnumerable<TerminalServerMessage> Read([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var buffer = new byte[16 * 1024];
            using var text = new MemoryStream();
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    CloseCode = (int?)result.CloseStatus ?? 1005;
                    CloseReason = result.CloseStatusDescription;
                    yield break;
                }

                await text.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken).ConfigureAwait(false);
                if (result.EndOfMessage)
                {
                    var json = Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
                    text.SetLength(0);
                    yield return TerminalSocketMessages.Parse(json);
                }
            }

            CloseCode ??= (int?)socket.CloseStatus ?? 1006;
        }

        public async Task<bool> Send(string json, CancellationToken cancellationToken)
        {
            if (socket.State != WebSocketState.Open)
            {
                return false;
            }

            await _sending.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, endOfMessage: true, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (Exception e) when (e is WebSocketException or ObjectDisposedException)
            {
                return false;   // the socket broke, or DisposeAsync ran while this send was in flight
            }
            finally
            {
                Release();
            }
        }

        // DisposeAsync may have disposed the semaphore while this send was in flight.
        private void Release()
        {
            try
            {
                _ = _sending.Release();
            }
            catch (ObjectDisposedException)
            {
                // the link was disposed: nothing is waiting on the semaphore
            }
        }

        public ValueTask DisposeAsync()
        {
            socket.Dispose();
            _sending.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

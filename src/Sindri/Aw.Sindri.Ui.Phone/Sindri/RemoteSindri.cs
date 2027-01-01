using System.Net;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Sindri;

/// <summary>
/// The desktop app's own client of Sindri's API, pointed at the link's local port and sending this phone's credential. The remote port reads the credential from
/// the same header the client uses for the desktop's token. A call is sent once: the client only sends again after a refusal the remote port never gives.
/// </summary>
internal static class RemoteSindri
{
    /// <summary>A handler for the forward: no proxy, no redirect and no cookie, so the credential can't go on to another address.</summary>
    internal static HttpMessageHandler Handler() => new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false };

    /// <summary>The one client the app calls Sindri with.</summary>
    internal static HttpMessageHandler Shared { get; } = Handler();

    private static HttpClient Asks { get; } = new(Shared, disposeHandler: false) { MaxResponseContentBufferSize = 64 * 1024 };

    // The client sends a call without a token when it can't be read. This phone's call would only be refused then, for a reason that isn't true, so it stays here
    // and gets the true one, in the shape of a refusal by Sindri.
    private const string KeyUnread = """{"title":"PHONE-KEY-UNREAD","detail":"This phone couldn't read its key for this computer, so nothing was sent. Unlock the phone and try again."}""";

    // A removed phone's reads are refused long before the link's next probe: each refusal asks for that probe now.
#pragma warning disable CA2000 // why: the client lives as long as the screens that hold it, and the handler under it is the app's own
    internal static HttpClient Watched(HttpMessageHandler sindri, Action refused) => new(new Refusals(sindri, refused), disposeHandler: false);
#pragma warning restore CA2000

    /// <summary>How long a read may take on a phone: a link that went quiet shows its line instead of a page that waits.</summary>
    internal static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(15);

    /// <summary>How long a call that changes something may take on a phone.</summary>
    internal static readonly TimeSpan WriteLimit = TimeSpan.FromSeconds(30);

    /// <summary>The address of the forward.</summary>
    internal static Uri Address(int localPort) => new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", localPort).Uri;

    /// <summary>The client of one computer. Every page calls through it, so this is where a call that reached nothing gets the phone's words.</summary>
    internal static SindriApiClient Client(HttpClient http, ILinkSecrets secrets, ComputerId computer, TimeProvider clock, string? name = null) =>
        new(http, new Credential(secrets, computer, unreadIsIo: true), clock)
        {
            Reword = lost => Away(lost, name),
            ReadLimit = ReadLimit,
            WriteLimit = WriteLimit,
            TakesViewsBehind = true,
        };

    // why: only a call that reached nothing or passed its deadline is worded here, told by its code, because its own text names an address and a port.
    // What Sindri itself refused stays as it said it.
    // A passed deadline reads the same and stays told apart by its kind: a start that passed it may still be going.
    private static Error Away(Error error, string? computer)
    {
        if (!string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal))
        {
            return error;
        }

        var away = SindriUiErrors.Unreachable.With($"{computer ?? "Your computer"} can't be reached right now.");
        return SindriUiErrors.IsDeadline(error) ? new Error(away.Code, ErrorKind.Timeout, away.Message) : away;
    }

    /// <summary>The live terminal's socket, with this phone's credential on the upgrade.</summary>
    internal static ITerminalConnector Terminals(ILinkSecrets secrets, ComputerId computer) =>
        new RefusedTerminals(new WebSocketTerminalConnector(new Credential(secrets, computer, unreadIsIo: false), onUpgrade: true), Asks, TimeProvider.System);

    private sealed class Refusals(HttpMessageHandler sindri, Action refused) : DelegatingHandler(sindri)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!request.Headers.Contains("X-Sindri-Token"))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(KeyUnread, Encoding.UTF8, "application/problem+json") };
            }

            var answer = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (answer.StatusCode == HttpStatusCode.Unauthorized)
            {
                refused();
            }

            return answer;
        }
    }

    // Read at each call, so a pairing that ends or starts again is what goes out. The client expects a token that can't be read to be an IOException.
    private sealed class Credential(ILinkSecrets secrets, ComputerId computer, bool unreadIsIo) : IHumanTokenSource
    {
        public string Location => "the phone's keychain";

        public async ValueTask<string?> Read(CancellationToken cancellationToken)
        {
            try
            {
                var credential = secrets is KeptSecrets kept
                    ? await kept.Credential(computer, cancellationToken).ConfigureAwait(false)
                    : (await secrets.Load(computer, cancellationToken).ConfigureAwait(false)).Credential;
                return credential?.Value;
            }
            catch (CryptographicException refused) when (unreadIsIo)
            {
                throw new IOException(refused.Message, refused);
            }
        }
    }
}

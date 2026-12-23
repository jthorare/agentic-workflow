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
    internal static HttpClient Shared { get; } = new(Handler());

    /// <summary>The address of the forward.</summary>
    internal static Uri Address(int localPort) => new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", localPort).Uri;

    internal static SindriApiClient Client(HttpClient http, ILinkSecrets secrets, ComputerId computer, TimeProvider clock) =>
        new(http, new Credential(secrets, computer), clock);

    /// <summary>The live terminal's socket, with this phone's credential on the upgrade.</summary>
    internal static ITerminalConnector Terminals(ILinkSecrets secrets, ComputerId computer) => new WebSocketTerminalConnector(new Credential(secrets, computer), onUpgrade: true);

    // Read at each call, so a pairing that ends or starts again is what goes out.
    private sealed class Credential(ILinkSecrets secrets, ComputerId computer) : IHumanTokenSource
    {
        public string Location => "the phone's keychain";

        public async ValueTask<string?> Read(CancellationToken cancellationToken) =>
            (await secrets.Load(computer, cancellationToken).ConfigureAwait(false)).Credential?.Value;
    }
}

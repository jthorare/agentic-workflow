using System.Threading.Channels;
using Aw.Kernel;
using Aw.RemoteLink.Core;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>The link's HTTP calls, with each good answer to the credential passed on: the app needs the pid and the epoch of the host's Sindri, and they change when it restarts.</summary>
internal sealed class HeardHttp(ILinkHttp http, ChannelWriter<HostNews> news) : ILinkHttp
{
    public ValueTask<ReachedAnswer> Reached(int localPort, CancellationToken cancellationToken) => http.Reached(localPort, cancellationToken);

    public ValueTask<Result<PairedDevice>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken) =>
        http.Pair(localPort, code, deviceName, cancellationToken);

    public async ValueTask<CheckAnswer> Check(int localPort, DeviceCredential credential, CancellationToken cancellationToken)
    {
        var answer = await http.Check(localPort, credential, cancellationToken).ConfigureAwait(false);
        if (answer.Kind == CheckKind.Ok)
        {
            _ = news.TryWrite(new HostNews(State: null, localPort, answer));
        }

        return answer;
    }
}

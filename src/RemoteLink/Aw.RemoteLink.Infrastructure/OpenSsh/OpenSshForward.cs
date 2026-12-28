using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>One port forward of the ssh program.</summary>
internal sealed class OpenSshForward(OpenSshSession session, int localPort, int remotePort) : ISshForward
{
    private int _closed;

    public int LocalPort => localPort;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            await session.Cancel(localPort, remotePort).ConfigureAwait(false);
        }
    }
}

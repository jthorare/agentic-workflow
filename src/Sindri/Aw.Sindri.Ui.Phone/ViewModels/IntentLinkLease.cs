using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Sindri;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// A reference-counted borrow of a warm <see cref="LinkSession"/> tunnel. While held, <see cref="LinkSession.StopAll"/> and computer switches wait for the lease
/// to drain before closing the underlying SSH forward so an in-flight headless call cannot be severed mid-request.
/// </summary>
internal sealed class IntentLinkLease : IDisposable
{
    private LinkSession? _session;

    internal IntentLinkLease(LinkSession session, ComputerId computerId, int localPort)
    {
        _session = session;
        ComputerId = computerId;
        LocalPort = localPort;
        Address = RemoteSindri.Address(localPort);
    }

    /// <summary>Gets the computer whose warm tunnel is borrowed.</summary>
    internal ComputerId ComputerId { get; }

    /// <summary>Gets the local loopback port of the borrowed forward.</summary>
    internal int LocalPort { get; }

    /// <summary>Gets the loopback base URI of the borrowed forward.</summary>
    internal Uri Address { get; }

    /// <summary>Gets a value indicating whether this lease has been released.</summary>
    internal bool IsReleased => Volatile.Read(ref _session) is null;

    /// <summary>Releases this borrow once; safe to call multiple times.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _session, value: null) is { } session)
        {
            session.ReleaseIntentLease(ComputerId);
        }
    }
}

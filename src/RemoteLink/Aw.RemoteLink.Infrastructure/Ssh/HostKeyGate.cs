using Aw.RemoteLink.Core;
using Renci.SshNet.Common;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>
/// Asks the trust callback about the host key once. SSH.NET raises its event again each time the session changes its keys, hours later maybe: the same key then gets
/// the same answer, and another key is refused without asking.
/// </summary>
internal sealed class HostKeyGate(Func<HostKeyOffer, bool> trust)
{
    private readonly Lock _lock = new();
    private HostKeyOffer? _first;
    private bool _trusted;

    /// <summary>Gets the key that was refused, or null.</summary>
    internal HostKeyOffer? Refused { get; private set; }

    internal void Answer(object? sender, HostKeyEventArgs shown)
    {
        var offer = new HostKeyOffer(shown.HostKeyName, shown.FingerPrintSHA256, shown.KeyLength);
        lock (_lock)
        {
            if (_first is null)
            {
                _first = offer;
                _trusted = trust(offer);
            }

            shown.CanTrust = _trusted && offer == _first;
            Refused = shown.CanTrust ? Refused : offer;
        }
    }
}

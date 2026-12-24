using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What the phone says by itself: the app left or came back, or the network changed. Every link hears that the app is off the screen. One computer is dialled for:
/// the connected one, else the current one while it is being dialled or couldn't be reached.
/// </summary>
internal sealed partial class LinkSession
{
    // The computer to dial at the return, kept over a lock that closed its link and over further leaves under that lock.
    private Computer? _wanted;

    private Computer? Reached => _up ?? (_removals.Count == 0 && IsSought(State) ? Current : null);

    /// <summary>The app left the screen: no computer counts as live until <see cref="Resume"/> proved it again, and nothing dials.</summary>
    internal void Suspend()
    {
        _wanted = Reached ?? _wanted;
        _links.Suspend();
    }

    /// <summary>
    /// The phone has another network. The connected computer's link is told, else the current one's; the link decides whether that means a dial. A link that is
    /// off the screen ignores it.
    /// </summary>
    internal void NetworkChanged()
    {
        if ((_up ?? Current) is { } computer)
        {
            _ = _links.Find(computer.Id)?.NetworkChanged();
        }
    }

    /// <summary>The app is back: the computer is probed, or dialled again when the lock closed it or nothing could be reached. It never pairs and never asks for a password.</summary>
    internal void Resume()
    {
        var computer = Reached ?? _wanted;
        _wanted = null;
        _links.Resume(computer?.Id);
    }

    /// <summary>Tells whether a return or a changed network dials this computer by itself, so that the words may promise it.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>True for a paired computer when no other one is connected.</returns>
    internal bool ConnectsByItself(Computer computer) => (_up is null || _up.Id == computer.Id) && _links.Find(computer.Id)?.HadCredential == true;

    private static bool IsSought(LinkState state) => state.Failure == LinkFailure.Unreachable
        || state.Phase is LinkPhase.Reaching or LinkPhase.SigningIn or LinkPhase.InstallingKey or LinkPhase.CheckingSindri or LinkPhase.Pairing or LinkPhase.OpeningPort;
}

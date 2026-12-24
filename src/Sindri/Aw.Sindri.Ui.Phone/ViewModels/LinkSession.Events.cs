using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What the phone says by itself: the app left or came back, or the network changed. It goes to the connected computer's link, and with none connected to the
/// current computer's when that one couldn't be reached, as after a start with no network.
/// </summary>
internal sealed partial class LinkSession
{
    // The computer that was told to suspend: it must be told of the return, also after the lock closed its link.
    private Computer? _suspended;
    private bool _away;

    private Computer? Reached => _up ?? (State.Failure == LinkFailure.Unreachable ? Current : null);

    /// <summary>The app left the screen: the computer doesn't count as live until <see cref="Resume"/> proved it again, and nothing dials.</summary>
    internal void Suspend()
    {
        (_away, _suspended) = (true, Reached);
        if (_suspended is { } computer)
        {
            _ = _links.Find(computer.Id)?.Suspend();
        }
    }

    /// <summary>The phone has another network. Under the lock there is no link to tell, and off the screen nothing is told.</summary>
    internal void NetworkChanged()
    {
        if (!_away && Reached is { } computer)
        {
            _ = _links.Find(computer.Id)?.NetworkChanged();
        }
    }

    /// <summary>The app is back: the computer is probed, or dialled again when the lock closed it or nothing could be reached. It never pairs and never asks for a password.</summary>
    internal void Resume()
    {
        var computer = _suspended ?? Reached;
        (_away, _suspended) = (false, null);
        if (computer is not null)
        {
            _ = _links.Find(computer.Id)?.Resume();
        }
    }
}

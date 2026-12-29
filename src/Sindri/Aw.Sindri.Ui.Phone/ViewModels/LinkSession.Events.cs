using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What the phone says by itself: the app left or came back, or the network changed. Every link hears that the app is off the screen. One computer is dialled for,
/// and <see cref="Reached"/> is the one rule that says which.
/// </summary>
internal sealed partial class LinkSession
{
    // The computer to dial at the return, as the rule said it while the links still stood: a lock closes them. A tap, a connect or a disconnect replaces it,
    // and ToDial drops one that rests on something only the person can answer.
    private Computer? _wanted;
    private bool _away;

    /// <summary>Gets or sets who is told that a call stopped because the phone couldn't save what has to be kept first.</summary>
    internal Action<Computer>? NotSaved { get; set; }

    /// <summary>Gets a value indicating whether the app is off the screen.</summary>
    internal bool IsAway => _away;

    private Computer? Up => _up is { } up && IsUp(StateOf(up.Id)) ? up : null;

    // The current computer, unless its key is being removed.
    private Computer? Picked => _removals.Count == 0 ? Current : null;

    // The connected computer; else the current one, while it is dialled or couldn't be reached; else the one that was connected, when it was lost that way.
    private Computer? Reached => Up ?? (IsSought(State) ? Picked : null) ?? (_up is { } last && IsSought(StateOf(last.Id)) ? last : null);

    private Computer? ToDial => Reached ?? (_wanted is { } wanted && !IsForThePerson(StateOf(wanted.Id)) ? wanted : null);

    /// <summary>A computer got a new name. Its link stays; what the session holds of it takes the name.</summary>
    /// <param name="computer">The same computer.</param>
    internal void Renamed(Computer computer)
    {
        Computer? Now(Computer? held) => held?.Id == computer.Id ? computer : held;
        (Current, _up, _wanted) = (Now(Current), Now(_up), Now(_wanted));
    }

    /// <summary>The app left the screen: no computer counts as live until <see cref="Resume"/> proved it again, and nothing dials.</summary>
    internal void Suspend()
    {
        _away = true;
        _wanted = ToDial;
        _links.Suspend();
    }

    /// <summary>The phone has another network. One link is told and decides whether that means a dial. A link that is off the screen ignores it.</summary>
    internal void NetworkChanged()
    {
        if ((Reached ?? Picked) is { } computer)
        {
            _ = _links.Find(computer.Id)?.NetworkChanged();
        }
    }

    /// <summary>The app is back: the computer is probed, or dialled again when the lock closed it or nothing could be reached. It never pairs and never asks for a password.</summary>
    internal void Resume()
    {
        _away = false;
        _links.Resume((Reached ?? _wanted)?.Id);
    }

    /// <summary>Tells whether a return or a changed network dials this computer by itself, so that the words may promise it.</summary>
    /// <param name="computer">Which computer.</param>
    /// <returns>True for a paired computer when no other one is connected.</returns>
    internal bool ConnectsByItself(Computer computer) => (Up is not { } up || up.Id == computer.Id) && _links.Find(computer.Id)?.HadCredential == true;

    // A first computer that isn't up can still be dialled, and then it would connect beside the picked one with no takeover to close it. One that is up, or
    // being reconnected, stays until the picked one is up.
    // One whose key is being removed is left to that: it never ends connected, and a close would stop the removal.
    private void LetGo(Computer? first, Computer picked)
    {
        if (first is null || first.Id == picked.Id || IsUp(StateOf(first.Id)) || _removals.Exists(r => r.Computer.Id == first.Id))
        {
            return;
        }

        if (_up?.Id == first.Id)
        {
            _up = null;
        }

        _ = Close(first.Id);   // not waited for: a close only ever ends in idle
    }

    private void TakeOver(Computer computer)
    {
        WasConnected = true;
        var before = _up;
        _up = computer;

        // why: a late word can arrive after the lock began to close the links, and then what the lock stored is what the unlock dials
        if (!_away)
        {
            _wanted = null;
        }

        if (before is not null && before.Id != computer.Id)
        {
            // Not waited for: the new computer is up, and closing the old link only ever ends in idle.
            _ = _links.Do(before.Id, static (link, _) => link.Disconnect(), CancellationToken.None).AsTask();
        }
    }

    // A refused key, a changed or unknown host key, a revoked device and another Sindri.
    private static bool IsForThePerson(LinkState state) => state.Phase == LinkPhase.CheckingHostKey || state.Failure is LinkFailure.KeyRejected
        or LinkFailure.KeyRejectedAfterInstall or LinkFailure.HostKeyChanged or LinkFailure.ComputerChanged or LinkFailure.AccessEnded;

    private static bool IsSought(LinkState state) => state.Failure is LinkFailure.Unreachable or LinkFailure.ConnectionRefused or LinkFailure.ConnectionLost
        || state.Phase is LinkPhase.Reaching or LinkPhase.SigningIn or LinkPhase.InstallingKey or LinkPhase.CheckingSindri or LinkPhase.Pairing or LinkPhase.OpeningPort;
}

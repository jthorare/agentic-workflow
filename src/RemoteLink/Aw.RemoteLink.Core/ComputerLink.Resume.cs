using System.Security.Cryptography;
using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The app leaves and comes back, or the phone changes its network: what no person asked for.</summary>
public sealed partial class ComputerLink
{
    /// <summary>
    /// Tells the link the app leaves the screen. iOS may freeze the app from here on, and a frozen session can die without a word, so a connected link turns into
    /// <see cref="LinkPhase.CheckingLink"/>. Nothing closes. Until <see cref="Resume"/> nothing is probed and nothing ends connected.
    /// </summary>
    /// <returns>The state now.</returns>
    public LinkState Suspend()
    {
        _box.Suspend();
        return _box.Current;
    }

    /// <summary>
    /// Tells the link that a call through it was refused, so the next probe starts at once. The probe decides what it means: only its own refused check ends the
    /// link with <see cref="LinkFailure.AccessEnded"/>. A probe that finds nothing counts as one miss, as on the timer. With no link up it does nothing.
    /// </summary>
    public void CheckNow()
    {
        LinkKeeper? keeper;
        lock (_lock)
        {
            keeper = _keeper;
        }

        keeper?.Wake();
    }

    /// <summary>
    /// Tells the link that the phone has another network. A connected link reads <see cref="LinkPhase.CheckingLink"/> and is raced as after a return; one that
    /// waits to try again tries at once. With the app off the screen, and with no link up, nothing is dialled.
    /// </summary>
    /// <returns>The state now.</returns>
    public LinkState NetworkChanged()
    {
        if (_box.Moved())
        {
            CheckNow();
        }

        return _box.Current;
    }

    /// <summary>
    /// Tells the link the app is back on the screen. What was proven before this call is old, so a connected link reads <see cref="LinkPhase.CheckingLink"/> until a
    /// new probe ends. The probe starts at once. When the old link has not answered within <see cref="LinkRules.ReturnPatience"/>, a new one is
    /// dialled beside it and the first that answers stays. When the session died while the phone slept, the link goes the same way as a drop: reconnecting, then
    /// connected again, maybe on another local port. From idle, and after <see cref="LinkFailure.ConnectionLost"/>, it dials again in the background when a device
    /// credential is stored; with none stored, idle stays idle. It never pairs and never needs a password. In every other state it does nothing.
    /// A caller that disconnects when the app locks awaits that <see cref="Disconnect"/> before it resumes.
    /// </summary>
    /// <returns>The state now; the change follows through the observer.</returns>
    public LinkState Resume()
    {
        _box.Resume();
        CheckNow();
        if (_box.Current is { Phase: LinkPhase.Idle } or { Phase: LinkPhase.Failed, Failure: LinkFailure.ConnectionLost })
        {
            StartConnectAgain();
        }

        return _box.Current;
    }

    // The dial that Resume starts runs in the background. The task is kept, and a failure ends in a Failed state, never unobserved. A Disconnect ends the dials
    // that were asked for before it, also one that has not begun yet; a Resume after that Disconnect starts its own.
    private void StartConnectAgain()
    {
        lock (_lock)
        {
            if (!_resumed.IsCompleted && _resumedAt == _closes)
            {
                return;
            }

            var (before, closes) = (_resumed, _closes);
            _resumedAt = closes;
            _resumed = Task.Run(
                async () =>
                {
                    await before.ConfigureAwait(false);
                    await BackgroundWork.Observe(async () => _ = await Operate(token => ResumeDial(closes, token), CancellationToken.None).ConfigureAwait(false), _box, "the dial after resume", CancellationToken.None).ConfigureAwait(false);
                },
                CancellationToken.None);
        }
    }

    // Resume's dial: the reconnect's rules (no pairing, no password) on a link that is idle or lost. No credential stored: nothing to dial with, so it stays as it is.
    private async ValueTask<Result<LinkState>> ResumeDial(int closes, CancellationToken cancellationToken)
    {
        if (ClosedSince(closes) || _box.Current is not ({ Phase: LinkPhase.Idle } or { Phase: LinkPhase.Failed, Failure: LinkFailure.ConnectionLost }))
        {
            return _box.Current;
        }

        try
        {
            return await DialAgain(cancellationToken).ConfigureAwait(false);
        }
        catch (CryptographicException refused)
        {
            // why: the phone can lock again before this has read the key. A lost link is dialled again at the next return, a failed one waits for a tap
            return Rest(LinkFailure.ConnectionLost, LinkKeeper.KeyRefused(refused));
        }
    }

    private async ValueTask<Result<LinkState>> DialAgain(CancellationToken cancellationToken)
    {
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        if (stored is { Credential: null, IsUnreadable: false })
        {
            return _box.Current;
        }

        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        return Finish(await _dialer.Dial(new DialPlan(SshSignIn.WithKey(signer), MayPair: false), stored, cancellationToken).ConfigureAwait(false));
    }
}

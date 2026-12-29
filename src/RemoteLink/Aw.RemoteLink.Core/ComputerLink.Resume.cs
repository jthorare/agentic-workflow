using System.Security.Cryptography;
using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The app leaves and comes back, or the phone changes its network: what no person asked for.</summary>
public sealed partial class ComputerLink
{
    // What asked for a dial, and so from which states it may dial. The larger one holds when two ask before the dial begins.
    private enum Redial
    {
        None,
        Unreachable, // a changed network: only a link that failed because nothing could be reached, after one try or after all of them
        AtRest, // a return: also an idle link, a lost one and a refused one
    }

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

    /// <summary>Gets a value indicating whether the last dial had a stored device credential, so that a return or a changed network can dial again by itself.</summary>
    public bool HadCredential => _dialer.HadCredential;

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
    /// The person asked for a try now: a reconnect that waits out its pause dials at once, and its count starts over. While a dial runs, and with no reconnect
    /// under way, this starts nothing, so there is never more than one dial.
    /// </summary>
    /// <returns>Ends when the try under way, or the one asked for, has ended; ended already when the link is making none.</returns>
    public Task DialNow()
    {
        LinkKeeper? keeper;
        lock (_lock)
        {
            keeper = _keeper;
        }

        return keeper?.DialNow() ?? Task.CompletedTask;
    }

    /// <summary>
    /// Tells the link that the phone has another network. A connected link reads <see cref="LinkPhase.CheckingLink"/> and is raced as after a return; one that
    /// waits to try again tries at once. After <see cref="LinkFailure.Unreachable"/>, also from a call that still runs, and after
    /// <see cref="LinkFailure.ConnectionLost"/> whose last try found nothing, it dials again in the background as <see cref="Resume"/> does. With the app off the screen, and in every other state with no link up, nothing is dialled.
    /// </summary>
    /// <returns>The state now.</returns>
    public LinkState NetworkChanged()
    {
        if (_box.Moved())
        {
            CheckNow();
            // why: the call is read first. One that ends between the two reads has set its state by then
            if (Calling() || NothingReached(_box.Current))
            {
                Ask(Redial.Unreachable);
            }
        }

        return _box.Current;
    }

    /// <summary>
    /// Tells the link the app is back on the screen. What was proven before this call is old, so a connected link reads <see cref="LinkPhase.CheckingLink"/> until a
    /// new probe ends. The probe starts at once. When the old link has not answered within <see cref="LinkRules.ReturnPatience"/>, a new one is
    /// dialled beside it and the first that answers stays. When the session died while the phone slept, the link goes the same way as a drop: reconnecting, then
    /// connected again, maybe on another local port. From idle, after <see cref="LinkFailure.ConnectionLost"/>, <see cref="LinkFailure.Unreachable"/> and
    /// <see cref="LinkFailure.ConnectionRefused"/>, it
    /// dials again in the background when a device credential is stored; with none stored, the link stays as it is. It never pairs and never needs a password. In every other state it does nothing.
    /// When that dial fails in a way <see cref="LinkRules.Retries"/> tries again, and the link was up before, with no pair, install or trust call since, it goes on as after a drop:
    /// <see cref="LinkPhase.Reconnecting"/>, with the same waits and the same bound.
    /// A caller that disconnects when the app locks awaits that <see cref="Disconnect"/> before it resumes.
    /// </summary>
    /// <returns>The state now; the change follows through the observer.</returns>
    public LinkState Resume()
    {
        _ = OnScreen();
        var calling = Calling();   // why: read before the state, as in NetworkChanged
        if (Eligible(Redial.AtRest))
        {
            Ask(Redial.AtRest);
        }
        else if (calling)
        {
            Ask(Redial.Unreachable);
        }

        return _box.Current;
    }

    // The app is back, and nothing is asked to dial.
    internal LinkState OnScreen()
    {
        _box.Resume();
        CheckNow();
        return _box.Current;
    }

    // For a test: whether a dial that no person asked for is asked and not over. It is set in the call that asks.
    internal bool IsDialPending
    {
        get
        {
            lock (_lock)
            {
                return _redialing;
            }
        }
    }

    // For a test: whether a "check now" is asked and the keeper hasn't taken it yet. With no keeper there is none.
    internal bool IsCheckAsked
    {
        get
        {
            lock (_lock)
            {
                return _keeper?.IsCheckAsked == true;
            }
        }
    }

    // For a test: ends when every check the keeper gave up has ended.
    internal Task ChecksGivenUp
    {
        get
        {
            lock (_lock)
            {
                return _keeper?.ChecksGivenUp ?? Task.CompletedTask;
            }
        }
    }

    // For a test: ends when the keeper has; ended already with none.
    internal Task KeeperRun
    {
        get
        {
            lock (_lock)
            {
                return _keeperTask;
            }
        }
    }

    private bool Calling()
    {
        lock (_lock)
        {
            return _busy;
        }
    }

    // The tries that ran out end as lost, with what the last of them found.
    private static bool NothingReached(LinkState state) =>
        state is { Failure: LinkFailure.Unreachable } or { Failure: LinkFailure.ConnectionLost, LastTry: LinkFailure.Unreachable };

    private bool Eligible(Redial wanted) => NothingReached(_box.Current)
        || (wanted == Redial.AtRest && _box.Current is { Phase: LinkPhase.Idle } or { Failure: LinkFailure.ConnectionLost or LinkFailure.ConnectionRefused });

    // One task makes these dials, one at a time. What is asked while a dial runs makes one more after it, when that one ended unreachable.
    private void Ask(Redial wanted)
    {
        lock (_lock)
        {
            _wanted = _wanted > wanted ? _wanted : wanted;
            if (_redialing)
            {
                return;
            }

            _redialing = true;
            _ = Task.Run(Redials, CancellationToken.None);
        }
    }

    // A failure ends in a Failed state, never unobserved. The call that runs ends first, and the gap is waited out before this takes the
    // link, so a tap in the meantime is not refused as busy. A Disconnect drops what was asked before it.
    private async Task Redials()
    {
        while (true)
        {
            await ActiveCall().ConfigureAwait(false);
            await _dialer.Pace.Wait(CancellationToken.None).ConfigureAwait(false);
            Redial wanted;
            int closes;
            lock (_lock)
            {
                (wanted, _wanted, closes) = (_wanted, Redial.None, _closes);
                if (wanted == Redial.None)
                {
                    _redialing = false;
                    return;
                }
            }

            await BackgroundWork.Observe(async () => _ = await Operate(token => RedialNow(wanted, closes, token), CancellationToken.None).ConfigureAwait(false), _box, "the dial after resume", CancellationToken.None).ConfigureAwait(false);
        }
    }

    // The reconnect's rules (no pairing, no password). No credential stored: nothing to dial with, so it stays as it is. Nothing dials off the screen.
    private async ValueTask<Result<LinkState>> RedialNow(Redial wanted, int closes, CancellationToken cancellationToken)
    {
        if (ClosedSince(closes) || _box.Suspended || !Eligible(wanted))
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
            var said = LinkKeeper.KeyRefused(refused);
            return _wasUp && !_box.Suspended
                ? GoOn(said, lastTry: null, _box.Round, keyRefused: true)
                : Rest(LinkState.Failed(LinkFailure.ConnectionLost, said) with { KeyUnusable = true });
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
        if (_box.Suspended)
        {
            return _box.Current;   // the app left during the reads: the next return dials
        }

        var round = _box.Round;
        _dialer.Pace.Began();
        var plan = new DialPlan(SshSignIn.WithKey(signer), MayPair: false);
        var outcome = await _dialer.Dial(plan, stored, cancellationToken).ConfigureAwait(false);
        return _wasUp && outcome is { Live: null, HostKey: null, Failure: { } failure } && LinkRules.Retries(failure, attempt: 1)
            ? GoOn(outcome.Detail ?? string.Empty, failure, round, keyRefused: false)
            : Finish(await ThroughStart(outcome, plan, stored, cancellationToken).ConfigureAwait(false));
    }

    // The keeper's reconnect takes over from the failed dial. The state comes first: the keeper's own next word must not be overwritten.
    private LinkState GoOn(string detail, LinkFailure? lastTry, int round, bool keyRefused)
    {
        _pending = PendingCall.None;
        var keeper = NewKeeper();
        keeper.GoingOn(round, keyRefused);
        _box.Set(LinkState.Reconnecting(attempt: 1, detail, lastTry) with { KeyUnusable = keyRefused });
        Keep(keeper, live: null, new WatchEnd(Final: null, detail, LastTry: lastTry));
        return _box.Current;
    }
}

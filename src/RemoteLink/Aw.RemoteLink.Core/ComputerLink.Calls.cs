using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>The calls a view model makes, each one a person's tap.</summary>
public sealed partial class ComputerLink
{
    /// <summary>
    /// Connects: reaches the computer, asks about the host key when none is pinned (the call then ends in <see cref="LinkPhase.CheckingHostKey"/> and waits for
    /// <see cref="TrustHostKey"/>), signs in with the phone's key, reads Sindri's status, opens the port, pairs when the phone has no credential, and ends connected.
    /// Already connected or reconnecting: nothing changes.
    /// </summary>
    /// <param name="cancellationToken">Ends the call; it ends in idle with nothing left open.</param>
    /// <returns>The state the call ended in, or the refusal when another call runs.</returns>
    public ValueTask<Result<LinkState>> Connect(CancellationToken cancellationToken) =>
        Operate(token => KeeperRuns ? Resting() : Begin(PendingCall.Connect, token), cancellationToken);

    /// <summary>
    /// Answers a pending host key question with yes: pins the key and goes on with the connect. A changed key also forgets the device credential and
    /// the paired install, because a changed key may be another machine.
    /// </summary>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the call ended in.</returns>
    public ValueTask<Result<LinkState>> TrustHostKey(CancellationToken cancellationToken) => Operate(Trust, cancellationToken);

    /// <summary>
    /// Signs in with the password once, adds the phone's own key to the computer's 'authorized_keys', closes, signs in again with the key and goes on as
    /// <see cref="Connect"/> does. The password lives only in this call: no field, state, error, log line or command holds it. With no pinned host key the call
    /// ends in <see cref="LinkPhase.CheckingHostKey"/>; after <see cref="TrustHostKey"/> the caller asks again.
    /// </summary>
    /// <param name="password">The computer's password.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the call ended in.</returns>
    public ValueTask<Result<LinkState>> InstallKey(LinkPassword password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        return Operate(token => KeeperRuns ? NotNow() : Install(password, token), cancellationToken);
    }

    /// <summary>
    /// Accepts another Sindri behind the computer (the state is Failed <see cref="LinkFailure.ComputerChanged"/>): in one store write it forgets the paired install
    /// and the device credential, so an old credential never goes to the new computer, then connects. Connect is a person's call, so it pairs anew.
    /// </summary>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the connect ended in.</returns>
    public ValueTask<Result<LinkState>> TrustComputerChange(CancellationToken cancellationToken) => Operate(AcceptChange, cancellationToken);

    /// <summary>Starts Sindri on the computer (a person's tap, offered after <see cref="LinkFailure.SindriNotRunning"/>), waits until it runs and connects.</summary>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the call ended in.</returns>
    public ValueTask<Result<LinkState>> StartSindri(CancellationToken cancellationToken) =>
        Operate(token => KeeperRuns ? NotNow() : Start(token), cancellationToken);

    /// <summary>Pairs again, replacing the stored credential, after the computer ended this phone's access. The only way a revoked phone pairs.</summary>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the call ended in.</returns>
    public ValueTask<Result<LinkState>> PairAgain(CancellationToken cancellationToken) =>
        Operate(token => KeeperRuns ? NotNow() : Begin(PendingCall.PairAgain, token), cancellationToken);

    /// <summary>
    /// The person's way out of <see cref="LinkFailure.SavedIdentityUnreadable"/>: forgets what can't be read, asks about the fingerprint as for a new computer,
    /// then pairs again.
    /// </summary>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the call ended in.</returns>
    public ValueTask<Result<LinkState>> CheckFingerprintAgain(CancellationToken cancellationToken) =>
        Operate(token => KeeperRuns ? NotNow() : Forget(token), cancellationToken);

    /// <summary>Removes the phone's line from the computer's 'authorized_keys' (exactly the lines with this computer's marker) and ends idle.</summary>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The state the call ended in.</returns>
    public ValueTask<Result<LinkState>> RemoveKeyFromComputer(CancellationToken cancellationToken) => Operate(RemoveKey, cancellationToken);

    private ValueTask<Result<LinkState>> Resting() => ValueTask.FromResult<Result<LinkState>>(_box.Current);

    private ValueTask<Result<LinkState>> NotNow() =>
        ValueTask.FromResult<Result<LinkState>>(RemoteLinkErrors.NotNow.With($"the link is {_box.Current.Phase}; disconnect first"));

    private async ValueTask<Result<LinkState>> Begin(PendingCall call, CancellationToken cancellationToken)
    {
        _pending = call;
        return await DialWithKey(call == PendingCall.PairAgain, afterInstall: false, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinkState>> DialWithKey(bool pairAgain, bool afterInstall, CancellationToken cancellationToken, bool mayPair = true)
    {
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        var plan = new DialPlan(SshSignIn.WithKey(signer), MayPair: mayPair, ForcePair: pairAgain, AfterInstall: afterInstall);
        return Finish(await _dialer.Dial(plan, stored, cancellationToken).ConfigureAwait(false));
    }

    // A live link starts its keeper; a host key question stays pending for the trust call; anything else is a resting failure.
    private Result<LinkState> Finish(DialOutcome outcome)
    {
        if (outcome.HostKey is null)
        {
            _pending = PendingCall.None;
        }

        // The state comes before the keeper: a link that drops at once must not read connected after the keeper said reconnecting.
        if (outcome.Live is { } live)
        {
            _box.Prove(live.LocalPort, live.Round);
            StartKeeper(live);
        }
        else
        {
            _box.Set(outcome.ToState());
        }

        return _box.Current;
    }

    private async ValueTask<Result<LinkState>> Trust(CancellationToken cancellationToken)
    {
        if (_box.Current is not { Phase: LinkPhase.CheckingHostKey, HostKey: { } seen })
        {
            return RemoteLinkErrors.NotNow.With("no host key waits for an answer");
        }

        var pin = new HostKeyPin(seen.Type, seen.Sha256);
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        await _ports.Secrets.Save(Computer.Id, seen.IsChanged ? new StoredLink(pin) : stored with { Pin = pin }, cancellationToken).ConfigureAwait(false);
        var call = _pending;
        if (call is PendingCall.Connect or PendingCall.PairAgain)
        {
            return await DialWithKey(call == PendingCall.PairAgain, afterInstall: false, cancellationToken).ConfigureAwait(false);
        }

        _pending = PendingCall.None;
        _box.Set(LinkState.Idle);
        return _box.Current;
    }

    // Resume's dial: the reconnect's rules (no pairing, no password) on a link that is idle or lost. No credential stored: nothing to dial with, so it stays as it is.
    private async ValueTask<Result<LinkState>> ResumeDial(int closes, CancellationToken cancellationToken)
    {
        if (ClosedSince(closes) || _box.Current is not ({ Phase: LinkPhase.Idle } or { Phase: LinkPhase.Failed, Failure: LinkFailure.ConnectionLost }))
        {
            return _box.Current;
        }

        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        if (stored is { Credential: null, IsUnreadable: false })
        {
            return _box.Current;
        }

        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        return Finish(await _dialer.Dial(new DialPlan(SshSignIn.WithKey(signer), MayPair: false), stored, cancellationToken).ConfigureAwait(false));
    }

    private async ValueTask<Result<LinkState>> AcceptChange(CancellationToken cancellationToken)
    {
        if (_box.Current is not { Phase: LinkPhase.Failed, Failure: LinkFailure.ComputerChanged })
        {
            return RemoteLinkErrors.NotNow.With("no change of computer waits for an answer");
        }

        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        await _ports.Secrets.Save(Computer.Id, stored with { Credential = null, Paired = null }, cancellationToken).ConfigureAwait(false);
        return await Begin(PendingCall.Connect, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinkState>> Forget(CancellationToken cancellationToken)
    {
        if (_box.Current is not { Phase: LinkPhase.Failed, Failure: LinkFailure.SavedIdentityUnreadable })
        {
            return RemoteLinkErrors.NotNow.With("what is saved about this computer reads fine");
        }

        await _ports.Secrets.Save(Computer.Id, StoredLink.Empty, cancellationToken).ConfigureAwait(false);
        return await Begin(PendingCall.Connect, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinkState>> Install(LinkPassword password, CancellationToken cancellationToken)
    {
        _pending = PendingCall.Install;
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        var command = AuthorizedKeyLine.Render(signer, Computer.Id.Value).Bind(AuthorizedKeysCommands.Install);
        if (command.IsError)
        {
            return Rest(LinkFailure.Other, command.Error.Message);
        }

        var opened = await _dialer.OpenSession(new DialPlan(SshSignIn.WithPassword(password), MayPair: true), stored, cancellationToken).ConfigureAwait(false);
        if (opened.Session is not { } session)
        {
            return Finish(opened.Stop ?? DialOutcome.Stop(LinkFailure.Other));
        }

        _box.Set(LinkState.InstallingKey);
        var ran = await RunAndRelease(session, command.Value, cancellationToken).ConfigureAwait(false);
        if (!AuthorizedKeysCommands.Installed(ran))
        {
            return Rest(LinkFailure.Other, $"adding the key failed: {LinkRules.LastLine(ran.Stderr)}");
        }

        _pending = PendingCall.None;
        return await DialWithKey(pairAgain: false, afterInstall: true, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinkState>> Start(CancellationToken cancellationToken)
    {
        _pending = PendingCall.None;
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        var opened = await _dialer.OpenSession(new DialPlan(SshSignIn.WithKey(signer), MayPair: true), stored, cancellationToken).ConfigureAwait(false);
        if (opened.Session is not { } session)
        {
            return Finish(opened.Stop ?? DialOutcome.Stop(LinkFailure.Other));
        }

        _box.Set(LinkState.CheckingSindri);
        LinkState? failed;
        try
        {
            failed = await StartOn(session, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            SideDispose.Of(session);
        }

        return failed is { } stop ? Rest(stop) : await DialWithKey(pairAgain: false, afterInstall: false, cancellationToken).ConfigureAwait(false);
    }

    // The start command returns at once (Sindri is detached) and Sindri opens its remote port a moment after it runs, so the status is read until it has an end:
    // the port is open, remote access is off, or the port is closed for a reason. Returns the failed state, or null to go on with the dial, which reads the status
    // again and names what is wrong with it.
    private async ValueTask<LinkState?> StartOn(ISshSession session, CancellationToken cancellationToken)
    {
        var started = await session.Run(SindriCommands.Start, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        if (LinkRules.NoSindri(started))
        {
            return LinkState.Failed(LinkFailure.SindriNotInstalled, "the computer has no 'sindri' command");
        }

        if (started is { TimedOut: false, ExitCode: not 0 })
        {
            return LinkState.Failed(LinkFailure.SindriNotRunning, $"starting Sindri failed: {LinkRules.LastLine(started.Stderr)}");
        }

        var running = false;
        var began = _environment.Clock.GetTimestamp();
        while (_environment.Clock.GetElapsedTime(began) < LinkRules.StartWithin)
        {
            var ran = await session.Run(SindriCommands.Status, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
            if (_ports.Answers.ReadStatus(ran.Stdout) is { IsSuccess: true } status)
            {
                running = status.Value.Running;
                if (running && StatusJudge.Settled(status.Value))
                {
                    return null;
                }
            }

            await Task.Delay(LinkRules.StartPollEvery, _environment.Clock, cancellationToken).ConfigureAwait(false);
        }

        return running ? null : LinkState.Failed(LinkFailure.SindriNotRunning, "Sindri didn't start within 30 seconds");
    }

    private async ValueTask<Result<LinkState>> RemoveKey(CancellationToken cancellationToken)
    {
        await StopKeeper().ConfigureAwait(false);
        var stored = await _ports.Secrets.Load(Computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(Computer.Id, cancellationToken).ConfigureAwait(false);
        var line = AuthorizedKeyLine.Render(signer, Computer.Id.Value);
        var command = line.IsError ? line.Error : AuthorizedKeysCommands.Remove(line.Value);
        if (command.IsError)
        {
            return Rest(LinkFailure.Other, command.Error.Message);
        }

        var opened = await _dialer.OpenSession(new DialPlan(SshSignIn.WithKey(signer), MayPair: true), stored, cancellationToken).ConfigureAwait(false);
        if (opened.Session is not { } session)
        {
            return Finish(opened.Stop ?? DialOutcome.Stop(LinkFailure.Other));
        }

        _box.Set(LinkState.InstallingKey);
        var ran = await RunAndRelease(session, command.Value, cancellationToken).ConfigureAwait(false);
        if (AuthorizedKeysCommands.Removed(ran))
        {
            return Rest(LinkState.Idle);
        }

        return Rest(LinkFailure.Other, ran.ExitCode == 0
            ? "the computer still takes this phone's key, but the key isn't in ~/.ssh/authorized_keys"
            : $"removing the key failed: {LinkRules.LastLine(ran.Stderr)}");
    }

    private static async ValueTask<SshRun> RunAndRelease(ISshSession session, string command, CancellationToken cancellationToken)
    {
        try
        {
            return await session.Run(command, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            SideDispose.Of(session);
        }
    }

    private Result<LinkState> Rest(LinkFailure failure, string detail) => Rest(LinkState.Failed(failure, detail));

    private Result<LinkState> Rest(LinkState state)
    {
        _box.Set(state);
        return _box.Current;
    }
}

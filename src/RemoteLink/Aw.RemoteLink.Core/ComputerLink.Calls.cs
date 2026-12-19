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
    /// Signs in with the password once, adds the phone's own key to the computer's <c>authorized_keys</c>, closes, signs in again with the key and goes on as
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

    /// <summary>Removes the phone's line from the computer's <c>authorized_keys</c> (exactly the lines with this computer's marker) and ends idle.</summary>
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

    private async ValueTask<Result<LinkState>> DialWithKey(bool pairAgain, bool afterInstall, CancellationToken cancellationToken)
    {
        var stored = await _ports.Secrets.Load(_computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(_computer.Id, cancellationToken).ConfigureAwait(false);
        var plan = new DialPlan(SshSignIn.WithKey(signer), MayPair: true, ForcePair: pairAgain, AfterInstall: afterInstall);
        return Finish(await _dialer.Dial(plan, stored, cancellationToken).ConfigureAwait(false));
    }

    // A live link starts its keeper; a host key question stays pending for the trust call; anything else is a resting failure.
    private Result<LinkState> Finish(DialOutcome outcome)
    {
        if (outcome.Live is { } live)
        {
            StartKeeper(live);
        }

        if (outcome.HostKey is null)
        {
            _pending = PendingCall.None;
        }

        _box.Set(outcome.ToState());
        return _box.Current;
    }

    private async ValueTask<Result<LinkState>> Trust(CancellationToken cancellationToken)
    {
        if (_box.Current is not { Phase: LinkPhase.CheckingHostKey, HostKey: { } seen })
        {
            return RemoteLinkErrors.NotNow.With("no host key waits for an answer");
        }

        var pin = new HostKeyPin(seen.Type, seen.Sha256);
        var stored = await _ports.Secrets.Load(_computer.Id, cancellationToken).ConfigureAwait(false);
        await _ports.Secrets.Save(_computer.Id, seen.IsChanged ? new StoredLink(pin) : stored with { Pin = pin }, cancellationToken).ConfigureAwait(false);
        var call = _pending;
        if (call is PendingCall.Connect or PendingCall.PairAgain)
        {
            return await DialWithKey(call == PendingCall.PairAgain, afterInstall: false, cancellationToken).ConfigureAwait(false);
        }

        _pending = PendingCall.None;
        _box.Set(LinkState.Idle);
        return _box.Current;
    }

    private async ValueTask<Result<LinkState>> Install(LinkPassword password, CancellationToken cancellationToken)
    {
        _pending = PendingCall.Install;
        var stored = await _ports.Secrets.Load(_computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(_computer.Id, cancellationToken).ConfigureAwait(false);
        var command = AuthorizedKeyLine.Render(signer, _computer.Id.Value).Bind(AuthorizedKeysCommands.Install);
        if (command.IsError)
        {
            return Rest(LinkFailure.Other, command.Error.Message);
        }

        var opened = await _dialer.OpenSession(new DialPlan(SshSignIn.WithPassword(password), MayPair: true), stored.Pin, cancellationToken).ConfigureAwait(false);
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
        var stored = await _ports.Secrets.Load(_computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(_computer.Id, cancellationToken).ConfigureAwait(false);
        var opened = await _dialer.OpenSession(new DialPlan(SshSignIn.WithKey(signer), MayPair: true), stored.Pin, cancellationToken).ConfigureAwait(false);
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

    // The start command returns at once (Sindri is detached), so the status is read until it says running. Returns the failed state, or null when it runs.
    private async ValueTask<LinkState?> StartOn(ISshSession session, CancellationToken cancellationToken)
    {
        var started = await session.Run(SindriCommands.Start, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        if (LinkRules.NoSindri(started))
        {
            return LinkState.Failed(LinkFailure.SindriNotInstalled, "the computer has no 'sindri' command");
        }

        var began = _environment.Clock.GetTimestamp();
        while (_environment.Clock.GetElapsedTime(began) < LinkRules.StartWithin)
        {
            var ran = await session.Run(SindriCommands.Status, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
            if (_ports.Answers.ReadStatus(ran.Stdout) is { IsSuccess: true } status && status.Value.Running)
            {
                return null;
            }

            await Task.Delay(LinkRules.StartPollEvery, _environment.Clock, cancellationToken).ConfigureAwait(false);
        }

        return LinkState.Failed(LinkFailure.SindriNotRunning, "Sindri didn't start within 30 seconds");
    }

    private async ValueTask<Result<LinkState>> RemoveKey(CancellationToken cancellationToken)
    {
        await StopKeeper().ConfigureAwait(false);
        var command = AuthorizedKeysCommands.Remove(_computer.Id.Value);
        if (command.IsError)
        {
            return Rest(LinkFailure.Other, command.Error.Message);
        }

        var stored = await _ports.Secrets.Load(_computer.Id, cancellationToken).ConfigureAwait(false);
        var signer = await _ports.Keys.KeyFor(_computer.Id, cancellationToken).ConfigureAwait(false);
        var opened = await _dialer.OpenSession(new DialPlan(SshSignIn.WithKey(signer), MayPair: true), stored.Pin, cancellationToken).ConfigureAwait(false);
        if (opened.Session is not { } session)
        {
            return Finish(opened.Stop ?? DialOutcome.Stop(LinkFailure.Other));
        }

        _box.Set(LinkState.InstallingKey);
        var ran = await RunAndRelease(session, command.Value, cancellationToken).ConfigureAwait(false);
        return AuthorizedKeysCommands.Removed(ran) ? Rest(LinkState.Idle) : Rest(LinkFailure.Other, $"removing the key failed: {LinkRules.LastLine(ran.Stderr)}");
    }

    private async ValueTask<SshRun> RunAndRelease(ISshSession session, string command, CancellationToken cancellationToken)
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

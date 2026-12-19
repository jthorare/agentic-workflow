namespace Aw.RemoteLink.Core;

/// <summary>
/// One try at a working link, in the order that keeps secrets safe: open and sign in (the host key pin decides), read Sindri's status, check the install id,
/// open the forward, wait until it answers with the SAME install id, and only then pair or send the credential. A session or forward the try opened
/// and can't hand back is released on the side before it returns.
/// </summary>
internal sealed class LinkDialer(Computer computer, LinkPorts ports, LinkEnvironment environment, LinkStateBox box)
{
    private static readonly Dictionary<SshOpenFailureKind, LinkFailure> _plain = new()
    {
        [SshOpenFailureKind.Refused] = LinkFailure.ConnectionRefused,
        [SshOpenFailureKind.Unreachable] = LinkFailure.Unreachable,
        [SshOpenFailureKind.TimedOut] = LinkFailure.Unreachable,
        [SshOpenFailureKind.NameNotFound] = LinkFailure.Unreachable,
        [SshOpenFailureKind.WrongPassword] = LinkFailure.WrongPassword,
        [SshOpenFailureKind.PasswordsNotAllowed] = LinkFailure.PasswordsNotAllowed,
    };

    /// <summary>Runs one try.</summary>
    /// <param name="plan">What the try may do.</param>
    /// <param name="stored">What the phone has stored for this computer.</param>
    /// <param name="cancellationToken">Ends the try; nothing it opened stays open.</param>
    /// <returns>A live link, a host key question or a failure.</returns>
    internal async ValueTask<DialOutcome> Dial(DialPlan plan, StoredLink stored, CancellationToken cancellationToken)
    {
        var opened = await OpenSession(plan, stored.Pin, cancellationToken).ConfigureAwait(false);
        if (opened.Session is not { } session)
        {
            return opened.Stop ?? DialOutcome.Stop(LinkFailure.Other);
        }

        var run = new DialRun(session, plan, stored);
        var outcome = DialOutcome.Stop(LinkFailure.Other);
        try
        {
            outcome = await Through(run, cancellationToken).ConfigureAwait(false);
            return outcome;
        }
        finally
        {
            if (outcome.Live is null)
            {
                SideDispose.Of(run.Forward, session);
            }
        }
    }

    /// <summary>Opens a session and signs in. The host key pin decides in the library's own callback: no person is waited for inside the open.</summary>
    /// <param name="plan">What the open may do.</param>
    /// <param name="pin">The trusted host key, or null.</param>
    /// <param name="cancellationToken">Ends the open.</param>
    /// <returns>The session, or the outcome that stops the dial.</returns>
    internal async ValueTask<OpenedSession> OpenSession(DialPlan plan, HostKeyPin? pin, CancellationToken cancellationToken)
    {
        Say(plan, LinkState.Reaching);
        var endpoint = new SshEndpoint(computer.Host, computer.Port, computer.User);
        var opened = await ports.Transport.Open(endpoint, plan.SignIn, offer => Trusted(plan, pin, offer), cancellationToken).ConfigureAwait(false);
        return opened.Session is { } session ? new OpenedSession(session, null) : new OpenedSession(null, OpenFailed(opened.Failure, plan, pin));
    }

    private bool Trusted(DialPlan plan, HostKeyPin? pin, HostKeyOffer offer)
    {
        var same = HostKeyRule.Decide(pin, offer) == HostKeyVerdict.Same;
        if (same)
        {
            Say(plan, LinkState.SigningIn);
        }

        return same;
    }

    private void Say(DialPlan plan, LinkState state)
    {
        if (!plan.Quiet)
        {
            box.Set(state);
        }
    }

    private static DialOutcome OpenFailed(SshOpenFailure? failure, DialPlan plan, HostKeyPin? pin)
    {
        if (failure is null)
        {
            return DialOutcome.Stop(LinkFailure.Other, "the ssh library gave no session and no reason");
        }

        return failure.Kind switch
        {
            SshOpenFailureKind.HostKeyRejected => KeyQuestion(failure, plan, pin),
            SshOpenFailureKind.KeyRejected => DialOutcome.Stop(plan.AfterInstall ? LinkFailure.KeyRejectedAfterInstall : LinkFailure.KeyRejected, failure.Text),
            _ => DialOutcome.Stop(_plain.GetValueOrDefault(failure.Kind, LinkFailure.Other), failure.Text),
        };
    }

    // A person is at the keyboard for connect and pair again: ask. A reconnect has nobody to ask: a key that is not the pinned one ends it.
    private static DialOutcome KeyQuestion(SshOpenFailure failure, DialPlan plan, HostKeyPin? pin)
    {
        if (failure.Offered is not { } offered)
        {
            return DialOutcome.Stop(LinkFailure.Other, "the computer showed no host key");
        }

        return plan.MayPair
            ? DialOutcome.Ask(HostKeySeen.From(offered, pin))
            : DialOutcome.Stop(LinkFailure.HostKeyChanged, "the computer's host key is not the one this phone trusts");
    }

    private async ValueTask<DialOutcome> Through(DialRun run, CancellationToken cancellationToken)
    {
        var stop = await CheckSindri(run, cancellationToken).ConfigureAwait(false)
            ?? await OpenPort(run, cancellationToken).ConfigureAwait(false)
            ?? await SignInSindri(run, cancellationToken).ConfigureAwait(false);
        if (stop is not null)
        {
            return stop;
        }

        return run.Forward is { } forward && run.Credential is { } credential
            ? DialOutcome.Ok(new LiveLink(run.Session, forward, run.Install, credential))
            : DialOutcome.Stop(LinkFailure.Other, "the link ended up without a forward or a credential");
    }

    private async ValueTask<DialOutcome?> CheckSindri(DialRun run, CancellationToken cancellationToken)
    {
        Say(run.Plan, LinkState.CheckingSindri);
        var ran = await run.Session.Run(SindriCommands.Status, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        if (ran.TimedOut)
        {
            return DialOutcome.Stop(LinkFailure.Unreachable, "the computer didn't answer in time");
        }

        if (LinkRules.NoSindri(ran))
        {
            return DialOutcome.Stop(LinkFailure.SindriNotInstalled, "the computer has no 'sindri' command");
        }

        var parsed = ports.Answers.ReadStatus(ran.Stdout);
        if (parsed.IsError)
        {
            return DialOutcome.Stop(LinkFailure.Other, LinkRules.Unreadable("remote status", ran));
        }

        return Unusable(parsed.Value) ?? Remember(run, parsed.Value);
    }

    private static DialOutcome? Unusable(SindriStatus status)
    {
        if (!status.Running)
        {
            return DialOutcome.Stop(LinkFailure.SindriNotRunning, "Sindri isn't running on the computer");
        }

        return status.Enabled == true && status.Listening
            ? null
            : status.Enabled == true
                ? DialOutcome.Stop(LinkFailure.Other, "remote access is on, but its port isn't listening (run 'sindri doctor' on the computer)")
                : DialOutcome.Stop(LinkFailure.RemoteOff, "remote access is off on the computer");
    }

    // No install id, no traffic: nothing could tell this Sindri from another program on the port, so no forward and no secret.
    // A paired phone also stops here when another install answers: the credential belongs to one install.
    private static DialOutcome? Remember(DialRun run, SindriStatus status)
    {
        if (status.Install is not { } install || status.RemotePort is not { } port)
        {
            return DialOutcome.Stop(LinkFailure.Other, "the computer named no install id or no remote port (update Sindri on the computer)");
        }

        if (run.Stored.Paired is { } paired && paired.Install != install)
        {
            return DialOutcome.Stop(LinkFailure.ComputerChanged, "another Sindri answers behind this computer than the one this phone paired with");
        }

        run.Install = install;
        run.RemotePort = port;
        return null;
    }

    private async ValueTask<DialOutcome?> OpenPort(DialRun run, CancellationToken cancellationToken)
    {
        Say(run.Plan, LinkState.OpeningPort);
        var forward = await run.Session.Forward(run.RemotePort, cancellationToken).ConfigureAwait(false);
        if (forward.IsError)
        {
            return DialOutcome.Stop(LinkFailure.Other, forward.Error.Message);
        }

        run.Forward = forward.Value;
        return await Ready(run, forward.Value.LocalPort, cancellationToken).ConfigureAwait(false);
    }

    // Ready: the far end answers through the forward with the install id the status named. A stale forward or another program on the port is not it.
    private async ValueTask<DialOutcome?> Ready(DialRun run, int port, CancellationToken cancellationToken)
    {
        var began = environment.Clock.GetTimestamp();
        while (environment.Clock.GetElapsedTime(began) < LinkRules.ReadyWithin)
        {
            if (run.Session.Dropped.IsCompleted)
            {
                return DialOutcome.Stop(LinkFailure.Unreachable, await run.Session.Dropped.ConfigureAwait(false));
            }

            var reached = await ports.Http.Reached(port, cancellationToken).ConfigureAwait(false);
            if (reached.Kind != ReachKind.NoAnswer)
            {
                return reached is { Kind: ReachKind.Sindri, Install: { } id } && id == run.Install
                    ? null
                    : DialOutcome.Stop(LinkFailure.ComputerChanged, "the forward reached something that is not that computer's Sindri");
            }

            await Task.Delay(LinkRules.PollEvery, environment.Clock, cancellationToken).ConfigureAwait(false);
        }

        return DialOutcome.Stop(LinkFailure.Unreachable, "nothing answered through the forward within 20 seconds");
    }

    // Pairing happens only for a person's tap (MayPair): connect with no credential, or pair again. A reconnect that finds no credential ends the access.
    private async ValueTask<DialOutcome?> SignInSindri(DialRun run, CancellationToken cancellationToken)
    {
        var port = run.Forward?.LocalPort ?? 0;
        var credential = run.Plan.ForcePair ? null : run.Stored.Credential;
        if (credential is null)
        {
            if (!run.Plan.MayPair)
            {
                return DialOutcome.Stop(LinkFailure.AccessEnded, "this phone isn't paired with the computer");
            }

            if (await PairNew(run, port, cancellationToken).ConfigureAwait(false) is { } refused)
            {
                return refused;
            }

            credential = run.Credential;
        }

        return credential is null ? DialOutcome.Stop(LinkFailure.Other, "pairing gave no credential") : await CheckCredential(run, port, credential, cancellationToken).ConfigureAwait(false);
    }

    // The code is minted over the signed-in ssh login and exchanged through the forward; it is in no command and no message.
    private async ValueTask<DialOutcome?> PairNew(DialRun run, int port, CancellationToken cancellationToken)
    {
        Say(run.Plan, LinkState.Pairing);
        var ran = await run.Session.Run(SindriCommands.Pair, LinkRules.CommandWithin, cancellationToken).ConfigureAwait(false);
        if (PairStop(ran) is { } stop)
        {
            return stop;
        }

        var code = ports.Answers.ReadPairCode(ran.Stdout);
        if (code.IsError)
        {
            return DialOutcome.Stop(LinkFailure.Other, LinkRules.Unreadable("remote pair", ran));
        }

        var paired = await ports.Http.Pair(port, code.Value, environment.DeviceName, cancellationToken).ConfigureAwait(false);
        if (paired.IsError)
        {
            return DialOutcome.Stop(LinkFailure.Other, paired.Error.Message);
        }

        run.Credential = paired.Value.Credential;
        var kept = run.Stored with { Credential = paired.Value.Credential, Paired = new PairedInstall(run.Install, paired.Value.Device) };
        await ports.Secrets.Save(computer.Id, kept, cancellationToken).ConfigureAwait(false);
        return null;
    }

    private static DialOutcome? PairStop(SshRun ran)
    {
        if (ran.TimedOut)
        {
            return DialOutcome.Stop(LinkFailure.Unreachable, "the computer didn't answer in time");
        }

        if (LinkRules.NoSindri(ran))
        {
            return DialOutcome.Stop(LinkFailure.SindriNotInstalled, "the computer has no 'sindri' command");
        }

        return ran.Stderr.Contains("SND-REMOTE-004", StringComparison.Ordinal)
            ? DialOutcome.Stop(LinkFailure.RemoteOff, "remote access is off on the computer")
            : null;
    }

    private async ValueTask<DialOutcome?> CheckCredential(DialRun run, int port, DeviceCredential credential, CancellationToken cancellationToken)
    {
        run.Credential = credential;
        var answer = await ports.Http.Check(port, credential, cancellationToken).ConfigureAwait(false);
        return answer.Kind switch
        {
            CheckKind.Ok => null,
            CheckKind.Lost => DialOutcome.Stop(LinkFailure.AccessEnded, "the computer no longer knows this phone"),
            CheckKind.NoAnswer => DialOutcome.Stop(LinkFailure.Unreachable, "nothing answered through the forward"),
            _ => DialOutcome.Stop(LinkFailure.Other, "the computer's Sindri gave an answer this app doesn't take"),
        };
    }
}

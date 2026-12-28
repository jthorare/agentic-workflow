using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sandbox.Denials;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// What the session routes and the silence sweep share (API spec §8.1, launcher L-9): the secret check, 'launch.session-reported' (the first valid id wins,
/// always before the launch's end) and 'session.ended' (with the cleanup of the launch's files). Every event carries the launch id.
/// </summary>
/// <param name="files">The launch's hash and per-launch files.</param>
/// <param name="liveness">The heartbeats.</param>
/// <param name="admission">The item of the launch and whether the entry accepts a reported id.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the events.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="clock">The time.</param>
public sealed partial class LaunchSessionEvents(ILaunchFiles files, LaunchLiveness liveness, ReportedIdAdmission admission, HeldLease held,
    ILedgerStore ledger, EventFactory events, TimeProvider clock) : ISandboxDenials
{
    /// <summary>How long the end of a session waits for the token totals before it ends without them.</summary>
    public static TimeSpan FinalTokensBudget { get; } = TimeSpan.FromSeconds(5);

    /// <summary>Checks the heartbeat's proof and records it in one turn with respect to session closure.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The wrapper's proof.</param>
    /// <param name="reported">The agent's session id, if known.</param>
    /// <param name="cancellationToken">Cancels the wait or append.</param>
    /// <returns>Success or why the proof or report failed.</returns>
    public async ValueTask<Result<Unit>> Beat(LaunchId launch, LaunchSecret secret, SessionId? reported, CancellationToken cancellationToken)
    {
        using var turn = await liveness.Sessions.Turn(launch, cancellationToken).ConfigureAwait(false);
        var proven = Verify(launch, secret);
        return proven.IsError ? proven : await Beat(launch, reported, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a call's secret against the launch's stored hash.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The secret the call carried.</param>
    /// <returns>Success, or SND-AUTH-003.</returns>
    public Result<Unit> Verify(LaunchId launch, LaunchSecret secret) => files.Verify(launch, secret);

    /// <summary>Starts the silence clock again and records the session id the heartbeat carries, once.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="reported">The agent's session id, or null.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Success, or why the ledger refused.</returns>
    public async ValueTask<Result<Unit>> Beat(LaunchId launch, SessionId? reported, CancellationToken cancellationToken)
    {
        var reports = await Report(launch, reported, cancellationToken).ConfigureAwait(false);
        if (reports.IsSuccess || IsPatternTimeout(reports.Error))
        {
            liveness.Beat(launch, clock.GetUtcNow());   // after the report: a heartbeat that comes back as an error doesn't restart the silence clock; a pattern timeout says nothing about the agent
        }

        return reports;
    }

    /// <summary>Whether <paramref name="error"/> says only that the session id pattern timed out (the launch itself is fine).</summary>
    /// <param name="error">The error from <see cref="Report"/>.</param>
    /// <returns>True for SND-LAUNCH-030.</returns>
    public static bool IsPatternTimeout(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return string.Equals(error.Code, SindriErrors.LaunchSessionIdTimedOut.Code, StringComparison.Ordinal);
    }

    /// <summary>Records the agent's session id as 'launch.session-reported', once, when the entry's pattern accepts it.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="reported">The agent's session id, or null.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Success, SND-LAUNCH-030 when the entry's pattern timed out on the id (nothing is recorded), or why the ledger refused.</returns>
    public async ValueTask<Result<Unit>> Report(LaunchId launch, SessionId? reported, CancellationToken cancellationToken)
    {
        if (reported is not { } id || liveness.IsReported(launch))
        {
            return Unit.Value;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var admitted = await admission.Admit(launch, id, cancellationToken).ConfigureAwait(false);
        if (admitted.TimedOut)
        {
            return SindriErrors.LaunchSessionIdTimedOut.With("the entry's sessionIdPattern timed out on the reported session id, so no id is recorded (the heartbeat still counts)");
        }

        if (!admitted.Accepted)
        {
            return Unit.Value;   // the entry's pattern refuses it: the heartbeat still counts, the id isn't recorded
        }

        var entry = events.Entry(EventTypes.LaunchSessionReported, new LaunchSessionReported(launch, id), $"{EventTypes.LaunchSessionReported}:{launch.Value}", admitted.Item);
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        liveness.MarkReported(launch);
        return Unit.Value;
    }

    /// <summary>Records the wrapper's last report and exit together, before a sweep or late heartbeat can intervene.</summary>
    /// <param name="ended">The exit or limit reached.</param>
    /// <param name="secret">The wrapper's proof.</param>
    /// <param name="reported">The agent's session id, if known.</param>
    /// <param name="sampler">The last usage sample.</param>
    /// <param name="cancellationToken">Cancels the wait or append.</param>
    /// <returns>Success or why the report or exit failed.</returns>
    public async ValueTask<Result<Unit>> Exit(SessionEnded ended, LaunchSecret secret, SessionId? reported, ISessionUsageSampler sampler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ended);
        ArgumentNullException.ThrowIfNull(sampler);
        using var turn = await liveness.Sessions.Turn(ended.Launch, cancellationToken).ConfigureAwait(false);
        var proven = Verify(ended.Launch, secret);
        if (proven.IsError)
        {
            return proven.Error;
        }

        var report = await Report(ended.Launch, reported, cancellationToken).ConfigureAwait(false);
        if (report.IsError && !IsPatternTimeout(report.Error))
        {
            return report.Error;
        }

        await FinalSample(sampler, ended.Launch, cancellationToken).ConfigureAwait(false);
        var result = await AppendInTurn(ended, cancellationToken).ConfigureAwait(false);
        return result.IsError ? result : report;   // a pattern timeout still ends the session
    }

    /// <summary>One last usage sample for every exit, a kill included, so the heaviest minute is not lost; a sample that fails never stops the end from being recorded.</summary>
    private static async ValueTask FinalSample(ISessionUsageSampler sampler, LaunchId launch, CancellationToken cancellationToken)
    {
        try
        {
            _ = await sampler.Flush(launch, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // why: the usage is a measurement, the end is a fact; the next ledger read shows the last tick's sample instead
        }
    }

    /// <summary>Appends 'session.ended', then deletes the launch's files and forgets its clock.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="reason">Exit, lost or limit.</param>
    /// <param name="exitCode">The exit code for an exit.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Success, or why the ledger refused (the files stay).</returns>
    public ValueTask<Result<Unit>> End(LaunchId launch, SessionEndReason reason, int? exitCode, CancellationToken cancellationToken) =>
        Append(new SessionEnded(launch, reason, exitCode), cancellationToken);

    /// <summary>Appends 'session.ended' for a sandbox limit kill (reason limit, with the kind, the limit and the peaks), then deletes the launch's files and forgets its clock.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="limit">Which limit, its value and the peaks.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Success, or why the ledger refused (the files stay).</returns>
    public ValueTask<Result<Unit>> EndByLimit(LaunchId launch, LimitEnd limit, CancellationToken cancellationToken) =>
        Append(SessionEnded.Limited(launch, limit), cancellationToken);

    /// <summary>Appends 'sandbox.limit-hit' for a limit reached without ending the session, once per launch and kind (the key carries n=1, so a repeat is recorded already and succeeds).</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The wrapper's proof.</param>
    /// <param name="kind">Which limit.</param>
    /// <param name="peak">The peak: a count for pids, bytes for memory and disk.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Success (also for a repeat), or why the ledger refused.</returns>
    public async ValueTask<Result<Unit>> LimitHit(LaunchId launch, LaunchSecret secret, LimitHitKind kind, long peak, CancellationToken cancellationToken)
    {
        using var turn = await liveness.Sessions.Turn(launch, cancellationToken).ConfigureAwait(false);
        var proven = Verify(launch, secret);
        if (proven.IsError)
        {
            return proven.Error;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var admitted = await admission.Admit(launch, id: null, cancellationToken).ConfigureAwait(false);
        var key = $"{EventTypes.SandboxLimitHit}:{launch.Value}:{kind.ToString().ToLowerInvariant()}:1";
        var appended = await ledger.Append(events.Entry(EventTypes.SandboxLimitHit, new SandboxLimitHit(launch, kind, peak), key, admitted.Item), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    /// <summary>Appends 'sandbox.denied' (the 1st, 10th or 100th denial of a target, or the first overflow of a kind), once per key; a repeat is recorded already and succeeds.</summary>
    /// <param name="denied">The event; its target is already scrubbed and cut by the run's counter.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>Success (also for a repeat), or why the ledger refused.</returns>
    public async ValueTask<Result<Unit>> Append(SandboxDenied denied, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(denied);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var admitted = await admission.Admit(denied.Launch, id: null, cancellationToken).ConfigureAwait(false);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(denied.Target)))[..12];
        var key = $"{EventTypes.SandboxDenied}:{denied.Launch.Value}:{denied.Kind.ToString().ToLowerInvariant()}:{hash}:{denied.Count}";
        var appended = await ledger.Append(events.Entry(EventTypes.SandboxDenied, denied, key, admitted.Item), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    /// <summary>Closes a sweep candidate only if no heartbeat refreshed it while the sweep processed other launches.</summary>
    /// <param name="launch">The candidate.</param>
    /// <param name="cancellationToken">Cancels the wait or append.</param>
    /// <returns>True if this sweep closed the launch.</returns>
    public async ValueTask<bool> EndIfSilent(LaunchId launch, CancellationToken cancellationToken)
    {
        using var turn = await liveness.Sessions.Turn(launch, cancellationToken).ConfigureAwait(false);
        return liveness.LastBeat(launch) is { } last && clock.GetUtcNow() - last >= LaunchRules.LostAfter
            && (await AppendInTurn(new SessionEnded(launch, SessionEndReason.Lost, ExitCode: null), cancellationToken).ConfigureAwait(false)).IsSuccess;
    }

    private async ValueTask<Result<Unit>> Append(SessionEnded ended, CancellationToken cancellationToken)
    {
        using var turn = await liveness.Sessions.Turn(ended.Launch, cancellationToken).ConfigureAwait(false);
        return await AppendInTurn(ended, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> AppendInTurn(SessionEnded ended, CancellationToken cancellationToken)
    {
        if (ended.Reason == SessionEndReason.Exit && liveness.IsInterrupting(ended.Launch))
        {
            ended = ended with { Reason = SessionEndReason.Interrupted, ExitCode = null };   // the wrapper's own report of the kill says exit too: whichever comes first records the stop
        }

        ended = ended with { TerminalClosed = ended.TerminalClosed && !liveness.IsStopping(ended.Launch) };
        var recorded = await Record(ended, still: null, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : Unit.Value;
    }

    // Records the end, in the launch's turn. False when still, asked right before the event is written, says that the session must stay.
    private async ValueTask<Result<bool>> Record(SessionEnded ended, Func<CancellationToken, ValueTask<bool>>? still, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var launch = ended.Launch;
        var admitted = await admission.Admit(launch, id: null, cancellationToken).ConfigureAwait(false);
        var (input, output) = await TokensWithin(launch, cancellationToken).ConfigureAwait(false);
        var key = await LaunchRevival.EndKey(ledger, launch, cancellationToken).ConfigureAwait(false);
        if (key.IsError)
        {
            return key.Error;
        }

        if (still is not null && !await still(cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var entry = events.Entry(EventTypes.SessionEnded, ended with { InputTokens = input, OutputTokens = output }, key.Value, admitted.Item);
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        if (ended.Reason == SessionEndReason.Lost)
        {
            files.Retire(launch);   // issue 6385: its agent may still run, and a person can bring it back
        }

        files.Forget(launch);
        liveness.End(launch);
        return true;
    }

    /// <summary>The final token totals, best effort: a read that takes longer than <see cref="FinalTokensBudget"/> gives none, so the end of the session never waits on a transcript.</summary>
    private async ValueTask<(long? Input, long? Output)> TokensWithin(LaunchId launch, CancellationToken cancellationToken)
    {
        using var bound = new CancellationTokenSource(FinalTokensBudget, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, bound.Token);
        try
        {
            return await admission.FinalTokens(launch, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null);
        }
    }
}

using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>
/// Lets another agent go on as the Mate (issue 5696): by itself when the running agent hits its usage limit (unless <c lang="text">workflow.agent.switchOnLimit: off</c>
/// or no other agent can start), or when the owner asks via <see cref="SwitchMateService"/> (right away, or on the next look once the running answer ends).
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateSwitcher(
    MateRunner runner,
    MateAgents agents,
    MateHandoff handoffs,
    IMateLimits limits,
    IMateRecordStore records,
    MateStarts starts)
{
    private const string Running = "running";
    private static readonly TimeSpan _fallbackOut = TimeSpan.FromHours(1);

    /// <summary>Clears any pending fast-look wait when the Mate is no longer waiting to switch.</summary>
    internal void ClearWait() => starts.SwitchWaits = false;

    /// <summary>Queues <paramref name="choice"/> to run as soon as the currently running answer ends.</summary>
    internal Result<MateStatus> Queue(MateRecord record, MateChoice choice, MateStatus live)
    {
        var saved = records.Save(record with { Next = choice });
        if (saved.IsError)
        {
            return saved.Error;
        }

        starts.SwitchWaits = true;
        var current = string.Equals(live.State, Running, StringComparison.Ordinal) ? live.With(record) : live;
        return current with { Note = MateWords.Coming(choice.Agent) };
    }

    /// <summary>Runs a queued owner switch once the running answer ends, or switches to the next agent when the running Mate hits its usage limit.</summary>
    /// <param name="record">The saved record (always wanted).</param>
    /// <param name="session">The session the collector last saw, or null.</param>
    /// <param name="cancellationToken">Cancels the checks and any start.</param>
    /// <returns>Success, or the error saving the record or starting the replacement.</returns>
    internal async ValueTask<Result<Unit>> Look(MateRecord record, ObservedSession? session, CancellationToken cancellationToken)
    {
        if (record.Next is { } next)
        {
            return await RunQueued(record, next, session, cancellationToken).ConfigureAwait(false);
        }

        starts.SwitchWaits = false;
        if (record.Agent is not { } agent)
        {
            return Unit.Value;
        }

        var hit = limits.Hit(agent, starts.Last) || await handoffs.ProxyOutage(record, starts.Last, cancellationToken).ConfigureAwait(false);
        if (!hit)
        {
            return MateWords.IsWaiting(record.Note) ? records.Save(record with { Note = null }) : Unit.Value;
        }

        return await runner.Confirm(cancellationToken).ConfigureAwait(false) is { Alive: true }
            ? await AfterLimit(record, agent, cancellationToken).ConfigureAwait(false)
            : Unit.Value;
    }

    /// <summary>Starts the Mate on <paramref name="choice"/> now, handing over the conversation when the agent changes. Restores the old conversation if the start fails.</summary>
    /// <param name="from">The record before the switch.</param>
    /// <param name="choice">The checked choice.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The started Mate's status, or SND-MATE-002 when the new agent could not start.</returns>
    internal async ValueTask<Result<MateStatus>> Asked(MateRecord from, MateChoice choice, CancellationToken cancellationToken)
    {
        var (before, next) = await Prepared(from, choice, cancellationToken).ConfigureAwait(false);
        var started = await TryStart(before, next, cancellationToken).ConfigureAwait(false);
        return started.IsSuccess
            ? runner.Say(started.Value, MateWords.Asked(choice.Agent))
            : await RestoreAfterAsk(from, choice.Agent, started.Error, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> RunQueued(MateRecord record, MateChoice next, ObservedSession? session, CancellationToken cancellationToken)
    {
        if (session?.State == SessionState.Running)
        {
            starts.SwitchWaits = true;
            return Unit.Value;
        }

        starts.SwitchWaits = false;
        var cleared = record with { Next = null };
        if (records.Save(cleared) is { IsError: true } unsaved)
        {
            return unsaved.Error;
        }

        if (await runner.Confirm(cancellationToken).ConfigureAwait(false) is not { Alive: true })
        {
            return Unit.Value;
        }

        var switched = await Asked(cleared, next, cancellationToken).ConfigureAwait(false);
        return switched.IsError ? switched.Error : Unit.Value;
    }

    private async ValueTask<Result<Unit>> AfterLimit(MateRecord record, AgentId agent, CancellationToken cancellationToken)
    {
        var (_, until) = agents.UsageOf(agent);
        if (!await agents.MaySwitch(cancellationToken).ConfigureAwait(false))
        {
            var when = await WhenText(record, agent, until, cancellationToken).ConfigureAwait(false);
            return WaitNote(record, MateWords.Waiting(agent, when, maySwitch: false));
        }

        var marked = WithOut(record, agent, until ?? (agents.Clock.GetUtcNow() + _fallbackOut));
        (AgentId Agent, string Reason)? failed = null;
        while (await agents.First(marked, agent, cancellationToken).ConfigureAwait(false) is { } next)
        {
            var left = await handoffs.Read(record, next.Agent, cancellationToken).ConfigureAwait(false);
            var started = await TryStart(marked with { Resent = left.Unanswered }, next with { Handoff = left.Text }, cancellationToken).ConfigureAwait(false);
            if (started.IsSuccess)
            {
                var said = runner.Say(started.Value, MateWords.AfterLimit(next.Agent, agent, UntilText(until, left.Resets)));
                return said.IsError ? said.Error : Unit.Value;
            }

            failed = (next.Agent, started.Error.Message);
            marked = WithOut(marked, next.Agent, agents.Clock.GetUtcNow() + _fallbackOut);
        }

        return failed is { } last
            ? await RestoreAfterLimit(record with { Out = marked.Out }, agent, last, cancellationToken).ConfigureAwait(false)
            : WaitNote(record, MateWords.Waiting(agent, await WhenText(record, agent, until, cancellationToken).ConfigureAwait(false), maySwitch: true));
    }

    private async ValueTask<(MateRecord? Resume, MateChoice Choice)> Prepared(MateRecord before, MateChoice choice, CancellationToken cancellationToken)
    {
        if (before.Agent is null)
        {
            return (null, choice);
        }

        if (before.Agent == choice.Agent)
        {
            return (before, choice);
        }

        var left = await handoffs.Read(before, choice.Agent, cancellationToken).ConfigureAwait(false);
        return (before with { Resent = left.Unanswered }, choice with { Handoff = left.Text });
    }

    private async ValueTask<Result<MateStatus>> TryStart(MateRecord? resume, MateChoice choice, CancellationToken cancellationToken)
    {
        var started = await runner.Replace(resume, choice, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        return string.Equals(started.Value.State, Running, StringComparison.Ordinal)
            ? started.Value
            : SindriErrors.MateStartFailed.With("it ended at once");
    }

    private async ValueTask<Result<MateStatus>> RestoreAfterAsk(MateRecord from, AgentId tried, Error failure, CancellationToken cancellationToken)
    {
        if (!from.Wanted || from.Agent is not { } previous)
        {
            return failure;
        }

        var restored = await runner.Replace(from, choice: null, cancellationToken).ConfigureAwait(false);
        var note = MateWords.NotStarted(tried, failure.Message, previous);
        if (restored.IsSuccess)
        {
            _ = runner.Say(restored.Value, note);
        }

        return SindriErrors.MateStartFailed.With(note);
    }

    private async ValueTask<Result<Unit>> RestoreAfterLimit(MateRecord record, AgentId previous, (AgentId Agent, string Reason) failed, CancellationToken cancellationToken)
    {
        var restored = await runner.Replace(record, choice: null, cancellationToken).ConfigureAwait(false);
        if (restored.IsError)
        {
            return restored.Error;
        }

        var said = runner.Say(restored.Value, MateWords.NotStarted(failed.Agent, failed.Reason, previous));
        return said.IsError ? said.Error : Unit.Value;
    }

    private async ValueTask<string> WhenText(MateRecord record, AgentId agent, DateTimeOffset? until, CancellationToken cancellationToken)
    {
        if (until is not null)
        {
            return MateWords.Until(until, agents.Clock);
        }

        var left = await handoffs.Read(record, agent, cancellationToken).ConfigureAwait(false);
        return UntilText(until: null, left.Resets);
    }

    private string UntilText(DateTimeOffset? until, string? resets) =>
        until is not null ? MateWords.Until(until, agents.Clock)
        : resets is { Length: > 0 } ? $" ({resets})"
        : string.Empty;

    private Result<Unit> WaitNote(MateRecord record, string note) =>
        string.Equals(record.Note, note, StringComparison.Ordinal) ? Unit.Value : records.Save(record with { Note = note });

    private static MateRecord WithOut(MateRecord record, AgentId agent, DateTimeOffset until) =>
        record with
        {
            Out = new Dictionary<string, DateTimeOffset>(record.Out ?? new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal), StringComparer.Ordinal)
            {
                [agent.Value] = until,
            },
        };
}

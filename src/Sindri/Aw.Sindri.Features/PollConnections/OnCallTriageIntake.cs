using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>
/// Native Linear on-call intake (#5249): runs during 'workflow-poll' ticks when 'boards.triage.enabled' is true.
/// Keeps dedicated on-call cursors in <see cref="IPollCursors"/> separate from workflow triggers, respects the poll interval,
/// baselines each event kind before emitting, rechecks current owner/label/state via <see cref="OnCallIntakeRules"/>,
/// deduplicates per delivery and per issue, and starts 'bug-to-pr' with fenced untrusted issue data (never auto-closing or auto-merging).
/// </summary>
internal sealed partial class OnCallTriageIntake(
    IConnectionStore connections,
    IEnumerable<IEventPoller> pollers,
    IPollCursors cursors,
    OnCallIntakeRuntime runtime,
    ILogger<OnCallTriageIntake>? logger = null)
{
    private const string LinearPreset = "linear";
    private const string ServiceActor = "service:linear-oncall-triage";
    private const string CursorPrefix = "oncall-triage:";

    internal static EventKind CursorKind(EventKind kind) => new(CursorPrefix + kind.Key);

    internal async ValueTask<IReadOnlyList<(ConnectionName Connection, string KindKey)>> WatchedKinds(CancellationToken cancellationToken)
    {
        var loaded = await runtime.Profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError || loaded.Value?.Profile is not { Boards.Triage.IsEnabled: true } profile)
        {
            return [];
        }

        var connection = await ResolveConnection(profile.Boards.Triage.Connection, cancellationToken).ConfigureAwait(false);
        return connection is null ? [] : [.. EventKinds(profile.Boards.Triage).Select(k => (connection.Name, CursorKind(k).Key))];
    }

    internal async ValueTask<Result<int>> Tick(bool catchUp, CancellationToken cancellationToken, LeaseGrant? grant = null)
    {
        var loaded = await runtime.Profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError || loaded.Value?.Profile is not { Boards.Triage.IsEnabled: true } profile)
        {
            return 0;
        }

        var connection = await ResolveConnection(profile.Boards.Triage.Connection, cancellationToken).ConfigureAwait(false);
        var poller = pollers.FirstOrDefault(static p => string.Equals(p.Preset, LinearPreset, StringComparison.Ordinal));
        if (connection is null || poller is null)
        {
            return 0;
        }

        var started = 0;
        foreach (var kind in EventKinds(profile.Boards.Triage))
        {
            var outcome = await PollKind(new PollStep(profile, connection, poller, kind, catchUp, grant), cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                return outcome.Error;
            }

            started += outcome.Value;
        }

        return started;
    }

    private async ValueTask<Result<int>> PollKind(PollStep step, CancellationToken cancellationToken)
    {
        var cursorKind = CursorKind(step.Kind);
        var saved = await cursors.Get(step.Connection.Name, cursorKind, cancellationToken).ConfigureAwait(false);
        if (saved.IsError)
        {
            return saved.Error;
        }

        var now = runtime.Clock.GetUtcNow();
        if (!PollConnectionsService.IsDue(saved.Value, step.CatchUp, PollInterval(step.Profile.Workflow?.Poll), now))
        {
            return 0;
        }

        var cursor = CursorOrEmpty(saved.Value, step.Connection.Name, cursorKind);
        var state = await runtime.Store.Read(cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var isBaseline = cursor.Value is null || state.Value.OnCallBaselineAt is null;
        var polled = await step.Poller.Poll(step.Connection, step.Kind, isBaseline ? null : cursor.Value, cancellationToken).ConfigureAwait(false);
        if (polled.IsError)
        {
            await SaveBackoff(cursor, retryAfter: null, now, cancellationToken).ConfigureAwait(false);
            return polled.Error;
        }

        if (polled.Value.RateLimited)
        {
            await SaveBackoff(cursor, polled.Value.RetryAfter, now, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        return await ProcessPoll(new PollCompletion(step.Profile, cursor, polled.Value, state.Value, isBaseline, now, step.Grant), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<int>> ProcessPoll(PollCompletion done, CancellationToken cancellationToken)
    {
        var started = 0;
        if (done.IsBaseline)
        {
            if (done.State.OnCallBaselineAt is null)
            {
                var marked = await runtime.Store.MarkOnCallBaseline(done.Now, cancellationToken).ConfigureAwait(false);
                if (marked.IsError)
                {
                    return marked.Error;
                }
            }
        }
        else
        {
            var processed = await DispatchEvents(done.Profile, done.Poll.Events, done.State, done.Grant, cancellationToken).ConfigureAwait(false);
            if (processed.IsError)
            {
                await SaveBackoff(done.Cursor, retryAfter: null, done.Now, cancellationToken).ConfigureAwait(false);
                return processed.Error;
            }

            started = processed.Value;
        }

        var nextCursor = done.Poll.NextCursor ?? done.Cursor.Value;
        var moved = !string.Equals(nextCursor, done.Cursor.Value, StringComparison.Ordinal);
        var updated = done.Cursor with { Value = nextCursor, UpdatedAt = moved ? done.Now : done.Cursor.UpdatedAt, LastPollAt = done.Now, BackoffUntil = null, Failures = 0 };
        var kept = await cursors.Save(updated, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : started;
    }

    private async ValueTask<Result<int>> DispatchEvents(
        SindriProfile profile,
        IReadOnlyList<PolledEvent> events,
        LinearTriageStateSnapshot state,
        LeaseGrant? grant,
        CancellationToken cancellationToken)
    {
        var context = new DispatchContext(
            profile,
            [.. (profile.Repos ?? []).Select(static r => r.Name)],
            new HashSet<string>(state.SeenDeliveries, StringComparer.Ordinal),
            state.OnCallBaselineAt,
            grant);
        var started = 0;
        foreach (var polled in events)
        {
            var outcome = await DispatchOne(context, polled, cancellationToken).ConfigureAwait(false);
            if (outcome.IsError)
            {
                return outcome.Error;
            }

            started += outcome.Value;
        }

        return started;
    }

    private async ValueTask<Result<int>> DispatchOne(DispatchContext context, PolledEvent polled, CancellationToken cancellationToken)
    {
        var candidate = OnCallIntakeCandidateMapper.From(polled);
        if (context.BaselineAt is { } baselineAt && candidate.OccurredAt < baselineAt)
        {
            return 0;
        }

        var decision = OnCallIntakeRules.Evaluate(
            candidate,
            new OnCallIntakeContext(context.Profile.Boards?.Triage, ViewerOf(polled), context.ProfileRepos, Baselined: true, context.Seen),
            static (source, body) => UntrustedFence.Wrap(source, author: null, body));
        if (decision.Outcome == OnCallIntakeOutcome.Skip)
        {
            return 0;
        }

        if (decision.Outcome == OnCallIntakeOutcome.Escalate)
        {
            var escalated = await Escalate(candidate, decision.Reason, context.Grant, cancellationToken).ConfigureAwait(false);
            if (escalated.IsError)
            {
                return escalated.Error;
            }

            MarkSeen(context.Seen, candidate);
            return 0;
        }

        var launched = await Launch(candidate, decision, cancellationToken).ConfigureAwait(false);
        if (launched.IsError)
        {
            return launched.Error;
        }

        MarkSeen(context.Seen, candidate);
        return launched.Value ? 1 : 0;
    }

    private static string? ViewerOf(PolledEvent polled) =>
        polled.Fields.TryGetValue("viewerId", out var viewerId) && !string.IsNullOrWhiteSpace(viewerId) ? viewerId : null;

    private async ValueTask<Result<Unit>> Escalate(
        OnCallIntakeCandidate candidate,
        string reason,
        LeaseGrant? grant,
        CancellationToken cancellationToken)
    {
        LogEscalated(candidate.Identifier, reason);
        if (grant is not null && runtime.Escalator is { } escalator)
        {
            var filed = await escalator.Escalate(candidate, reason, grant, cancellationToken).ConfigureAwait(false);
            if (filed.IsError)
            {
                return filed.Error;
            }
        }

        return await RecordSeen(candidate, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Connection?> ResolveConnection(string? configured, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(configured) && ConnectionName.Parse(configured.Trim()) is { IsSuccess: true } parsed)
        {
            var one = await connections.Get(parsed.Value, cancellationToken).ConfigureAwait(false);
            return one.IsSuccess && one.Value is { Status: ConnectionStatus.Connected } found ? found : null;
        }

        var listed = await connections.List(cancellationToken).ConfigureAwait(false);
        return listed.IsSuccess
            ? listed.Value.FirstOrDefault(static c => c.Status == ConnectionStatus.Connected && string.Equals(c.Preset, LinearPreset, StringComparison.Ordinal))
            : null;
    }

    private async ValueTask SaveBackoff(PollCursor cursor, TimeSpan? retryAfter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var next = PollBackoff.Next(cursor.Failures, retryAfter, now);
        _ = await cursors.Save(cursor with { LastPollAt = now, BackoffUntil = next.Until, Failures = next.Failures }, cancellationToken).ConfigureAwait(false);
    }

    private static PollCursor CursorOrEmpty(PollCursor? saved, ConnectionName connection, EventKind cursorKind) =>
        saved ?? new PollCursor(connection, cursorKind, Value: null, UpdatedAt: null, LastPollAt: null, BackoffUntil: null, Failures: 0);

    private static TimeSpan PollInterval(PollSettings? settings) =>
        TimeSpan.FromSeconds(settings?.IntervalSeconds is > 0 ? settings.IntervalSeconds.Value : PollSettings.DefaultIntervalSeconds);

    private static IReadOnlyList<EventKind> EventKinds(BoardTriageSettings settings) =>
        string.IsNullOrWhiteSpace(settings.BugLabel)
            ? [EventKind.LinearIssueAssigned]
            : [EventKind.LinearIssueAssigned, EventKind.LinearIssueLabeled];

    private void LogEscalated(string identifier, string reason)
    {
        if (logger is not null)
        {
            LogIntakeEscalated(logger, identifier, reason);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "On-call Linear intake escalated {IssueKey} for owner decision ({Reason})")]
    private static partial void LogIntakeEscalated(ILogger logger, string issueKey, string reason);

    private sealed record PollStep(SindriProfile Profile, Connection Connection, IEventPoller Poller, EventKind Kind, bool CatchUp, LeaseGrant? Grant);

    private sealed record PollCompletion(SindriProfile Profile, PollCursor Cursor, PollResult Poll, LinearTriageStateSnapshot State, bool IsBaseline, DateTimeOffset Now, LeaseGrant? Grant);

    private sealed record DispatchContext(SindriProfile Profile, string[] ProfileRepos, HashSet<string> Seen, DateTimeOffset? BaselineAt, LeaseGrant? Grant);
}

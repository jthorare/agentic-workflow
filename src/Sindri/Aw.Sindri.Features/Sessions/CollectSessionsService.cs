using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Sessions;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// One pass of the session collector (collector spec §4.1): discovers the sessions, merges their states, publishes the snapshot and works out which changes are worth
/// a ledger row. It writes nothing but the in-memory snapshot and, after a good pass, prunes dead sessions' hook files.
/// </summary>
internal sealed partial class CollectSessionsService(SessionDiscovery discovery, SessionObserver observer, CollectorMemory memory, ISessionSnapshot snapshot, TimeProvider clock, ILogger<CollectSessionsService> logger)
    : IService<CollectSessionsRequest, CollectSessionsResponse>
{
    public async ValueTask<Result<CollectSessionsResponse>> Handle(CollectSessionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        if (!discovery.IsEnabled())
        {
            memory.History = new Dictionary<SessionRef, IReadOnlyList<SessionStateEntry>>();
            memory.ListedAt = null;
            memory.OverrunsInARow = 0;
            Publish([], [], [SessionProblems.Disabled], now);
            return new CollectSessionsResponse(memory.Pending, Good: false, Sessions: 0, Pruned: 0);
        }

        var found = await Discover(request.Budget, cancellationToken).ConfigureAwait(false);
        memory.OverrunsInARow = found is null ? memory.OverrunsInARow + 1 : 0;
        if (found is null || !found.Good)
        {
            KeepPrevious([.. found?.Problems ?? [OverrunRow(now)]], now);
            return new CollectSessionsResponse(memory.Pending, Good: false, Sessions: 0, Pruned: 0) { Overran = found is null };
        }

        var sessions = Observe(found.Candidates, now);
        sessions = KeepUnknown(sessions, found.Unknown);
        var diff = FleetChangeRules.Diff(memory.Tracker, sessions, now, goodPass: true);
        var ended = memory.Ending(sessions, now);
        memory.Tracker = diff.State;
        memory.Pending = Capped([.. memory.Pending, .. diff.Changes]);   // kept until the ledger has them (RecordFleetChangesService clears what it appended)
        LogHostChanges(sessions);
        memory.Previous = sessions.ToDictionary(static s => s.Ref);
        memory.Ended = ended;
        memory.History = StateHistoryRules.Next(memory.History, sessions);
        memory.ListedAt = now;
        Publish(WithoutOldState(sessions, found.Unknown), ended, found.Problems, now);
        return new CollectSessionsResponse(memory.Pending, Good: true, sessions.Count, discovery.Prune([.. sessions.Select(static s => s.Ref)], now));
    }

    /// <summary>A ledger that stays unwritable can't grow the queue without bound: past the cap the oldest changes are dropped, and the first drop is logged.</summary>
    private List<FleetChange> Capped(List<FleetChange> pending)
    {
        if (pending.Count <= CollectorMemory.PendingCap)
        {
            memory.PendingOverflowLogged &= pending.Count >= CollectorMemory.PendingCap;   // logged again if it overflows again later
            return pending;
        }

        if (!memory.PendingOverflowLogged)
        {
            memory.PendingOverflowLogged = true;
            LogOverflow(logger, CollectorMemory.PendingCap);
        }

        return pending[^CollectorMemory.PendingCap..];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The session collector holds {Cap} fleet changes the ledger hasn't taken; the oldest are dropped from here on")]
    private static partial void LogOverflow(ILogger logger, int cap);

    /// <summary>One debug line per session whose host kind changed (refs and kinds only: no socket path, no cwd, no title).</summary>
    private void LogHostChanges(List<ObservedSession> sessions)
    {
        if (!logger.IsEnabled(LogLevel.Debug))
        {
            return;
        }

        foreach (var session in sessions.Where(s => HostChanged(memory.Previous.GetValueOrDefault(s.Ref)?.Host, s.Host)))
        {
            LogHost(logger, session.Ref, session.Host.Kind, session.Host.Tmux?.SocketKind ?? "-");
        }
    }

    private static bool HostChanged(HostInfo? before, HostInfo now) =>
        before?.Kind != now.Kind || before?.Tmux?.SocketKind != now.Tmux?.SocketKind;

    [LoggerMessage(Level = LogLevel.Debug, Message = "session {Ref} host {Kind} tmux socket kind {SocketKind}")]
    private static partial void LogHost(ILogger logger, SessionRef @ref, string kind, string socketKind);

    private async Task<Discovered?> Discover(TimeSpan budget, CancellationToken cancellationToken)
    {
        try
        {
            return await Task.Run(() => discovery.Discover(budget, cancellationToken), cancellationToken).ConfigureAwait(false);   // null: the process table overran
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new Discovered([], [], Good: false);   // shutting down: no pass, no problem row, nothing published as a failure
        }
    }

    private List<ObservedSession> Observe(IReadOnlyList<Candidate> candidates, DateTimeOffset now) =>
    [
        .. candidates.GroupBy(static c => c.Ref).Select(static g => g.First())
            .Select(c => observer.Observe(c, now, memory.Previous.GetValueOrDefault(c.Ref)))
            .OrderBy(static s => s.Ref.ToString(), StringComparer.Ordinal),
    ];

    /// <summary>
    /// A process that couldn't be classified this pass (its environment was unreadable) keeps the row last pass showed, whichever path built it this time: no 'gone',
    /// no 'appeared', no lost lane or launch. Its state is published as unknown. One never shown before stays out until a pass can read it. A reused pid (other start ticks) inherits nothing.
    /// </summary>
    private List<ObservedSession> KeepUnknown(List<ObservedSession> sessions, IReadOnlyCollection<(int Pid, long StartTicks)> unknown)
    {
        if (unknown.Count == 0)
        {
            return sessions;
        }

        var kept = memory.Previous.Values.Where(p => unknown.Contains((p.Pid, p.StartTicks))).ToList();
        return [.. sessions.Where(s => !unknown.Contains((s.Pid, s.StartTicks))).Concat(kept).OrderBy(static s => s.Ref.ToString(), StringComparer.Ordinal)];
    }

    // why: a state that was not read this pass is not a read one, and the idle sweep reminds and ends a session on it (issue 6649). Only the published
    // snapshot forgets it: the ledger's changes and the next passes go on from the last read one, so a late read makes no new 'asking'.
    private static List<ObservedSession> WithoutOldState(List<ObservedSession> sessions, IReadOnlyCollection<(int Pid, long StartTicks)> unknown) =>
        [.. sessions.Select(s => unknown.Contains((s.Pid, s.StartTicks)) ? s with { State = SessionState.Unknown, Source = StateSource.None, Reason = null, Tool = null, Estimated = false } : s)];

    /// <summary>The overrun row; from the third overrun in a row it says how old the kept list is, since nothing else shows its age (#4244).</summary>
    private SessionProblem OverrunRow(DateTimeOffset now)
    {
        var row = memory.OverrunsInARow < SessionProblems.StaleAfter ? SessionProblems.Overrun : SessionProblems.Stale(memory.OverrunsInARow, now - memory.ListedAt);

        // why: with no list yet nothing has been seen, and the row's source is how a terminal knows that a session it can't find may still run
        return memory.ListedAt is null ? row with { Source = "processes" } : row;
    }

    private void KeepPrevious(List<SessionProblem> problems, DateTimeOffset now)
    {
        var last = snapshot.Current;
        // why: before the first good pass there is no list to keep, and an empty one would read as "nothing runs"
        var none = memory.ListedAt is null ? UnavailableReasons.ToError(UnavailableReason.NotReadYet) : null;
        Publish(last?.Sessions ?? [], last?.RecentlyEnded ?? [], problems, last?.ObservedAt ?? now, none);
    }

    private void Publish(IReadOnlyList<ObservedSession> sessions, IReadOnlyList<EndedSession> ended, IReadOnlyList<SessionProblem> problems, DateTimeOffset at, Error? none = null)
    {
        // why: with no list, the first row names the fault, and that is the scan's, not one that every pass carries
        var fixedRows = discovery.StaticProblems();
        List<SessionProblem> rows = none is null ? [.. fixedRows, .. problems] : [.. problems, .. fixedRows];
        snapshot.Publish(new SessionSnapshot(sessions, ended, rows, at) { History = memory.History, NoListYet = none });
    }
}

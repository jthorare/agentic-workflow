using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>
/// The live sessions (collector spec CA-1): the collector's snapshot, trimmed to the caller. A session caller sees only its repo's rows and none of the human-only fields;
/// the head counts cover what the caller may see, before the request's filters. SND-SESSION-002 replaces the list.
/// </summary>
internal sealed class ListSessionsService(ISessionSnapshot snapshot, IAgentCatalog catalog, IApprovedProfile approvals, ICallerContextAccessor callers, TimeProvider clock, ListSessionsLaunchFacts launchFacts, ListSessionsBoardScope boardScope)
    : IService<ListSessionsRequest, SessionList>
{
    internal const string EmptyText = "No agent sessions are running.";

    public async ValueTask<Result<SessionList>> Handle(ListSessionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("the session list needs a caller");
        }

        if (snapshot.Current is not { } current)
        {
            return new SessionList([], [], [], new SessionCounts(0, 0, 0), EmptyText, clock.GetUtcNow());
        }

        if (SessionRows.Unavailable(current.Problems) is { } unavailable)
        {
            return unavailable;
        }

        var paths = await RepoPaths(cancellationToken).ConfigureAwait(false);
        var visible = current.Sessions;
        var scope = await boardScope.For(request.Board, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var matching = visible.Where(s => Matches(request, s) && (scope.Value is not { } onBoard || BoardSessionScope.Matches(s, onBoard.Board, onBoard.Linked))).ToList();
        var endedVisible = current.RecentlyEnded;
        var facts = await ReadFacts(paths, matching, endedVisible, cancellationToken).ConfigureAwait(false);
        List<SessionRow> shown = [.. matching.Select(s => Row(s, facts, live: true))];
        List<EndedSessionRow> ended = [.. endedVisible.Select(e => Ended(e, facts))];
        var counts = new SessionCounts(visible.Count, visible.Count(static s => s.State == SessionState.Asking), visible.Count(static s => s.LaunchId is null));
        var spend = SessionSpendRules.Totals(shown.Select(static r => r.Spend), launchFacts.TodaySpend(catalog));
        return new SessionList(shown, ended, current.Problems, counts, shown.Count == 0 ? EmptyText : null, current.ObservedAt) { Spend = spend };
    }

    private async ValueTask<RowFacts> ReadFacts(
        IReadOnlyDictionary<string, string> paths, IReadOnlyList<ObservedSession> matching, IReadOnlyList<EndedSession> ended, CancellationToken cancellationToken)
    {
        LaunchId[] launchIds = [.. matching.Concat(ended.Select(static e => e.Session)).Select(static s => s.LaunchId).OfType<LaunchId>()];
        var steps = await launchFacts.Steps(launchIds, cancellationToken).ConfigureAwait(false);
        var sandboxed = await launchFacts.Sandboxes(launchIds, cancellationToken).ConfigureAwait(false);
        var needs = await launchFacts.NeedsYou(cancellationToken).ConfigureAwait(false);
        var spends = await launchFacts.Spends(matching, cancellationToken).ConfigureAwait(false);
        return new RowFacts(paths, steps, sandboxed, needs, spends);
    }

    private static bool Matches(ListSessionsRequest request, ObservedSession s) =>
        (request.Provider is not { } provider || s.Ref.Provider.Equals(provider))
        && (request.State is not { } state || s.State == state)
        && (request.Repo is not { } repo || Equals(s.Repo, repo))
        && (request.InWorkflow is not { } inWorkflow || (s.LaunchId is not null) == inWorkflow);

    private SessionRow Row(ObservedSession s, RowFacts facts, bool live) =>
        SessionRows.Of(s, catalog.Resolve(s.Ref.Provider), s.Repo is { } repo ? facts.Paths.GetValueOrDefault(repo.Value) : null, s.LaunchId is { } launch ? facts.Steps.GetValueOrDefault(launch) : null,
            s.LaunchId is { } sandboxLaunch ? facts.Sandboxed.GetValueOrDefault(sandboxLaunch) : null) with
        {
            NeedsYou = live ? SessionNeedsRules.For(s, facts.Needs) : null,
            Spend = live ? facts.Spends.GetValueOrDefault(s.Ref) : null,
        };

    private EndedSessionRow Ended(EndedSession e, RowFacts facts) =>
        new(Row(e.Session, facts, live: false), e.EndedAt, SessionRows.Resume(e.Session, catalog.Resolve(e.Session.Ref.Provider)));

    private async ValueTask<IReadOnlyDictionary<string, string>> RepoPaths(CancellationToken cancellationToken)
    {
        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        return approved.IsSuccess && approved.Value is { } loaded
            ? (loaded.Profile.Repos ?? []).GroupBy(static r => r.Name, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First().Path, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }

    private sealed record RowFacts(
        IReadOnlyDictionary<string, string> Paths,
        IReadOnlyDictionary<LaunchId, LaunchStep> Steps,
        IReadOnlyDictionary<LaunchId, SessionSandbox> Sandboxed,
        IReadOnlyList<HomeRow> Needs,
        IReadOnlyDictionary<SessionRef, SessionSpend> Spends);
}

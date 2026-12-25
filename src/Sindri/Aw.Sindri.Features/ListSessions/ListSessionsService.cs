using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>
/// The live sessions (collector spec CA-1): the collector's snapshot, trimmed to the caller. A session caller sees only its repo's rows and none of the human-only fields;
/// the head counts cover what the caller may see, before the request's filters. SND-SESSION-002 replaces the list.
/// </summary>
internal sealed class ListSessionsService(ISessionSnapshot snapshot, IAgentCatalog catalog, IApprovedProfile approvals, ICallerContextAccessor callers, TimeProvider clock, ListSessionsFacts sources, ListSessionsBoardScope boardScope)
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

        var matching = visible.Where(s => Matches(request, s) && (scope.Value is not { } onBoard || BoardSessionScope.Matches(s, onBoard.Board, onBoard.Linked, onBoard.Clones))).ToList();
        var endedVisible = current.RecentlyEnded;
        var facts = await ReadFacts(paths, matching, endedVisible, cancellationToken).ConfigureAwait(false);
        var shown = matching.Select(s => LaunchNames.Named(Row(s, facts, live: true), facts.Names)).ToList();
        var ended = endedVisible.Select(e => Ended(e, facts)).Select(e => e with { Session = LaunchNames.Named(e.Session, facts.Names) }).ToList();
        var counts = new SessionCounts(visible.Count, visible.Count(static s => s.State == SessionState.Asking), visible.Count(static s => s.LaunchId is null));
        return new SessionList(shown, ended, current.Problems, counts, shown.Count == 0 ? EmptyText : null, current.ObservedAt);
    }

    private async ValueTask<RowFacts> ReadFacts(
        IReadOnlyDictionary<string, string> paths, IReadOnlyList<ObservedSession> matching, IReadOnlyList<EndedSession> ended, CancellationToken cancellationToken)
    {
        var launchIds = matching.Concat(ended.Select(static e => e.Session)).Select(static s => s.LaunchId).OfType<LaunchId>().ToList();
        var steps = await sources.Launches.Steps(launchIds, cancellationToken).ConfigureAwait(false);
        var sandboxed = await sources.Launches.Sandboxes(launchIds, cancellationToken).ConfigureAwait(false);
        var names = await sources.Launches.Names(steps, cancellationToken).ConfigureAwait(false);
        var needs = await sources.NeedsYou(cancellationToken).ConfigureAwait(false);
        return new RowFacts(paths, steps, sandboxed, names, needs);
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
        };

    private EndedSessionRow Ended(EndedSession e, RowFacts facts) =>
        new(Row(e.Session, facts, live: false), e.EndedAt, SessionRows.Resume(e.Session, catalog.Resolve(e.Session.Ref.Provider))) { Cwd = FolderFor(e.Session) };

    // The folder is a path on this computer, often below the home folder: a paired device gets none (it can't paste the command there anyway).
    private string? FolderFor(ObservedSession session) => callers.Current is { Class: CallerClass.RemoteHuman } ? null : session.Cwd;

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
        IReadOnlyDictionary<LaunchId, string> Names,
        IReadOnlyList<HomeRow> Needs);
}

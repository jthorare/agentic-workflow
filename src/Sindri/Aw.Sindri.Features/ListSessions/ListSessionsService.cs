using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>
/// The live sessions (collector spec CA-1): the collector's snapshot, trimmed to the caller. A session caller sees only its repo's rows and none of the human-only fields;
/// the head counts cover what the caller may see, before the request's filters. SND-SESSION-002 replaces the list.
/// </summary>
internal sealed class ListSessionsService(ISessionSnapshot snapshot, IAgentCatalog catalog, SessionCheckouts checkouts, ICallerContextAccessor callers, TimeProvider clock, LaunchFacts launchFacts, ListSessionsBoardScope boardScope)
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

        var paths = await checkouts.Paths(cancellationToken).ConfigureAwait(false);
        var visible = current.Sessions;
        var scope = await boardScope.For(request.Board, cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var matching = visible.Where(s => Matches(request, s) && (scope.Value is not { } onBoard || BoardSessionScope.Matches(s, onBoard.Board, onBoard.Linked, onBoard.Clones))).ToList();
        var endedVisible = current.RecentlyEnded;
        var steps = await launchFacts.Steps(matching.Concat(endedVisible.Select(static e => e.Session)).Select(static s => s.LaunchId).OfType<LaunchId>(), cancellationToken).ConfigureAwait(false);
        var sandboxed = await launchFacts.Sandboxes(matching.Concat(endedVisible.Select(static e => e.Session)).Select(static s => s.LaunchId).OfType<LaunchId>(), cancellationToken).ConfigureAwait(false);
        var names = await launchFacts.Names(steps, cancellationToken).ConfigureAwait(false);
        var shown = matching.Select(s => launchFacts.WithOwnWork(LaunchNames.Named(Row(s, paths, steps, sandboxed), names))).ToList();
        await NameCardAgents(shown, cancellationToken).ConfigureAwait(false);
        var ended = endedVisible.Select(e => Ended(e, paths, steps, sandboxed)).Select(e => e with { Session = LaunchNames.Named(e.Session, names) }).ToList();
        var counts = new SessionCounts(visible.Count, visible.Count(static s => s.State == SessionState.Asking), visible.Count(static s => s.LaunchId is null));
        var rows = await launchFacts.WithQuota(shown, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return new SessionList(rows, ended, current.Problems, counts, shown.Count == 0 ? EmptyText : null, current.ObservedAt);
    }

    private async ValueTask NameCardAgents(List<SessionRow> shown, CancellationToken cancellationToken)
    {
        if (callers.Current?.Class is CallerClass.Human or CallerClass.RemoteHuman)
        {
            for (var i = 0; i < shown.Count; i++)
            {
                shown[i] = await launchFacts.WithCard(shown[i], cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static bool Matches(ListSessionsRequest request, ObservedSession s) =>
        (request.Provider is not { } provider || s.Ref.Provider.Equals(provider))
        && (request.State is not { } state || s.State == state)
        && (request.Repo is not { } repo || Equals(s.Repo, repo))
        && (request.InWorkflow is not { } inWorkflow || (s.LaunchId is not null) == inWorkflow);

    private SessionRow Row(ObservedSession s, IReadOnlyDictionary<string, string> paths, IReadOnlyDictionary<LaunchId, LaunchStep> steps, IReadOnlyDictionary<LaunchId, SessionSandbox> sandboxed) =>
        SessionRows.Of(checkouts.Resolved(s), catalog.Resolve(s.Ref.Provider), s.Repo is { } repo ? paths.GetValueOrDefault(repo.Value) : null, s.LaunchId is { } launch ? steps.GetValueOrDefault(launch) : null,
            s.LaunchId is { } sandboxLaunch ? sandboxed.GetValueOrDefault(sandboxLaunch) : null);

    private EndedSessionRow Ended(EndedSession e, IReadOnlyDictionary<string, string> paths, IReadOnlyDictionary<LaunchId, LaunchStep> steps, IReadOnlyDictionary<LaunchId, SessionSandbox> sandboxed) =>
        new(Row(e.Session, paths, steps, sandboxed), e.EndedAt, SessionRows.Resume(e.Session, catalog.Resolve(e.Session.Ref.Provider))) { Cwd = FolderFor(e.Session) };

    // The folder is a path on this computer, often below the home folder: a paired device gets none (it can't paste the command there anyway).
    private string? FolderFor(ObservedSession session) => callers.Current is { Class: CallerClass.RemoteHuman } ? null : session.Cwd;
}

using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.GetSession;

/// <summary>
/// One live session (collector spec CA-2). A ref that is unknown or ended answers SND-SESSION-404. Every caller gets the directory, the socket and the state history.
/// </summary>
internal sealed class GetSessionService(ISessionSnapshot snapshot, IAgentCatalog catalog, SessionCheckouts checkouts,
    ICallerContextAccessor callers, LaunchFacts launchFacts, SessionPicks? picks = null)
    : IService<GetSessionRequest, SessionView>
{
    public async ValueTask<Result<SessionView>> Handle(GetSessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("a session needs a caller");
        }

        var now = snapshot.Current;   // one read: the check, the row and the history all come from the same pass
        if (now is not null && SessionRows.Unavailable(now.Problems) is { } unavailable)
        {
            return unavailable;
        }

        var found = now is null ? null : SessionRows.Find(now, request.Ref);
        if (now is null || found is null)
        {
            return SindriErrors.SessionNotFound.With("no live session has that ref");
        }

        var path = found.Repo is { } repo ? (await checkouts.Paths(cancellationToken).ConfigureAwait(false)).GetValueOrDefault(repo.Value) : null;
        var row = await Row(found, path, cancellationToken).ConfigureAwait(false);
        return new SessionView(SessionRows.WithSocket(row, found), found.Cwd, now.History.GetValueOrDefault(found.Ref) ?? [], now.ObservedAt)
        {
            ModelPick = await Pick(found, cancellationToken).ConfigureAwait(false),
        };
    }

    private async ValueTask<SessionModelPick?> Pick(ObservedSession session, CancellationToken cancellationToken) =>
        picks is not null && session.LaunchId is { } launch && callers.Current is { } caller && OwnerCaller.IsPerson(caller)
            ? await picks.Of(launch, cancellationToken).ConfigureAwait(false)
            : null;

    private async ValueTask<SessionRow> Row(ObservedSession session, string? path, CancellationToken cancellationToken)
    {
        LaunchId[] ids = session.LaunchId is { } id ? [id] : [];
        var steps = await launchFacts.Steps(ids, cancellationToken).ConfigureAwait(false);
        var sandboxed = await launchFacts.Sandboxes(ids, cancellationToken).ConfigureAwait(false);
        var names = await launchFacts.Names(steps, cancellationToken).ConfigureAwait(false);
        var row = SessionRows.Of(checkouts.Resolved(session), catalog.Resolve(session.Ref.Provider), path, session.LaunchId is { } launch ? steps.GetValueOrDefault(launch) : null,
            session.LaunchId is { } sandboxLaunch ? sandboxed.GetValueOrDefault(sandboxLaunch) : null);
        var named = launchFacts.WithOwnWork(LaunchNames.Named(row, names));
        return callers.Current?.Class is CallerClass.Human or CallerClass.RemoteHuman
            ? await launchFacts.WithCard(named, cancellationToken).ConfigureAwait(false)
            : named;
    }
}

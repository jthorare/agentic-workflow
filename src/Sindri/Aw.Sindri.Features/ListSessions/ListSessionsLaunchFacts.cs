using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>The launch steps, sandboxes, Home attention rows and usage facts behind the sessions a list shows (one place for the reads, so the list service stays within its dependency limit).</summary>
internal sealed class ListSessionsLaunchFacts(ILaunchViews launches, ISessionSandboxes sandboxes, IHomeViewReader home, ILaunchUsage usage, ILaunchSpend spend)
{
    private static readonly HomeState[] _open = [HomeState.Open];

    internal ValueTask<IReadOnlyDictionary<LaunchId, LaunchStep>> Steps(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSteps.Of(launches, ids, cancellationToken);

    internal ValueTask<IReadOnlyDictionary<LaunchId, SessionSandbox>> Sandboxes(IEnumerable<LaunchId> ids, CancellationToken cancellationToken) =>
        LaunchSandboxes.Of(launches, sandboxes, ids, cancellationToken);

    internal async ValueTask<IReadOnlyList<HomeRow>> NeedsYou(CancellationToken cancellationToken)
    {
        var page = await home.List(new HomeQuery(HomeGroup.NeedsYou, _open, After: null, HomePaging.MaxLimit, Channel: null), cancellationToken).ConfigureAwait(false);
        return page.IsSuccess ? page.Value.Rows : [];
    }

    internal async ValueTask<IReadOnlyDictionary<SessionRef, SessionSpend>> Spends(IReadOnlyList<ObservedSession> sessions, CancellationToken cancellationToken)
    {
        var byRef = new Dictionary<SessionRef, SessionSpend>();
        foreach (var session in sessions.Where(static s => s.IdKnown))
        {
            if (SessionSpendRules.Of(await usage.OfSession(session.Ref.Provider, session.Ref.Id, cancellationToken).ConfigureAwait(false)) is { } rowSpend)
            {
                byRef[session.Ref] = rowSpend;
            }
        }

        return byRef;
    }

    internal IReadOnlyList<AgentSpend> TodaySpend(IAgentCatalog catalog) =>
        [.. catalog.All.Select(e => spend.Peek(e.Id)).Where(static p => p.Landed).Select(static p => p.Spend).OfType<AgentSpend>().Where(static s => s.Tokens > 0)];
}

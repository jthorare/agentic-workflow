using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>The launch facts and Home attention rows behind the sessions a list shows (one place for both, so the list service stays within its dependency limit).</summary>
internal sealed class ListSessionsFacts(LaunchFacts launches, IHomeViewReader home)
{
    private static readonly HomeState[] _open = [HomeState.Open];

    internal LaunchFacts Launches { get; } = launches;

    internal async ValueTask<IReadOnlyList<HomeRow>> NeedsYou(CancellationToken cancellationToken)
    {
        var page = await home.List(new HomeQuery(HomeGroup.NeedsYou, _open, After: null, HomePaging.MaxLimit, Channel: null), cancellationToken).ConfigureAwait(false);
        return page.IsSuccess ? page.Value.Rows : [];
    }
}

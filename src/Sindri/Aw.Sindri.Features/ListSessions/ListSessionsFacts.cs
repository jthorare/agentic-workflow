using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>The launch facts and Home attention rows behind the sessions a list shows (one place for both, so the list service stays within its dependency limit).</summary>
internal sealed class ListSessionsFacts(LaunchFacts launches, IHomeViewReader home)
{
    // why: the view serves 200 rows a page; the walk is capped instead of trusted to end
    private const int MaxPages = 50;
    private static readonly HomeState[] _open = [HomeState.Open];

    internal LaunchFacts Launches { get; } = launches;

    internal async ValueTask<IReadOnlyList<HomeRow>> NeedsYou(CancellationToken cancellationToken)
    {
        var rows = new List<HomeRow>();
        string? after = null;
        for (var page = 0; page < MaxPages; page++)
        {
            var read = await home.List(new HomeQuery(HomeGroup.NeedsYou, _open, after, HomePaging.MaxLimit, Channel: null), cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                break;
            }

            rows.AddRange(read.Value.Rows);
            if (read.Value.Cursor is not { } next)
            {
                break;
            }

            after = next;
        }

        return rows;
    }
}

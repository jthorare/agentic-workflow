using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Views;

/// <summary>The Home page's read port over the 'home-rows' view (<see cref="IHomeViewReader"/>): rows and edges read through the views reader, ranked and paged by <see cref="HomePaging"/> (rank at read, so it is never stale).</summary>
/// <param name="views">The views reader; it never creates views.db, so a box with no views yet has an empty Home.</param>
/// <param name="profile">The live profile, read at each call: its 'home.rank.weights' replace the spec's weights, and no profile (or an invalid one) keeps the defaults.</param>
internal sealed class SqliteHomeView(IViewReader views, IApprovedProfile profile) : IHomeViewReader
{
    public async ValueTask<Result<HomePage>> List(HomeQuery query, CancellationToken cancellationToken)
    {
        var rows = await views.List<HomeRow>(ViewNames.HomeRows, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var edges = await views.List<HomeEdge>(ViewNames.HomeLinks, cancellationToken).ConfigureAwait(false);
        if (edges.IsError)
        {
            return edges.Error;
        }

        var weights = await Weights(cancellationToken).ConfigureAwait(false);
        return weights.IsError ? weights.Error : HomePaging.Page(rows.Value, edges.Value, query, weights.Value);
    }

    public async ValueTask<Result<HomeRow?>> Get(HomeRowId id, CancellationToken cancellationToken)
    {
        var rows = await views.List<HomeRow>(ViewNames.HomeRows, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var edges = await views.List<HomeEdge>(ViewNames.HomeLinks, cancellationToken).ConfigureAwait(false);
        if (edges.IsError)
        {
            return edges.Error;
        }

        var weights = await Weights(cancellationToken).ConfigureAwait(false);
        return weights.IsError ? weights.Error : HomePaging.Ranked(rows.Value, edges.Value, id, weights.Value);
    }

    private async ValueTask<Result<HomeWeights>> Weights(CancellationToken cancellationToken)
    {
        var loaded = await profile.ForRead(cancellationToken).ConfigureAwait(false);
        return loaded.IsError ? loaded.Error : HomeSettings.Weights(loaded.Value?.Profile);
    }
}

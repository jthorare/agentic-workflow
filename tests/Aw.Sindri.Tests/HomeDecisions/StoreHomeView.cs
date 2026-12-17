using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.HomeDecisions;

/// <summary>The Home rows of the views store, paged by the one rule (the real reader is the same two lines over SQLite).</summary>
/// <param name="views">The views store.</param>
internal sealed class StoreHomeView(IViewReader views) : IHomeViewReader
{
    public async ValueTask<Result<HomePage>> List(HomeQuery query, CancellationToken cancellationToken)
    {
        var rows = await views.List<HomeRow>(ViewNames.HomeRows, cancellationToken);
        return rows.IsError ? rows.Error : HomePaging.Page(rows.Value, query);
    }

    public async ValueTask<Result<HomeRow?>> Get(HomeRowId id, CancellationToken cancellationToken) =>
        await views.Get<HomeRow>(ViewNames.HomeRows, id.Value, cancellationToken);
}

using Aw.Kernel;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.Api;

/// <summary>The concepts route (<see cref="SindriApiClient"/>, continued).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<ContextConceptsView>> ContextConcepts(Uri api, ConceptsQuery query, CancellationToken cancellationToken) =>
        Get<ContextConceptsView>(api, ContextRoutes.Concepts(query), cancellationToken);

    /// <inheritdoc />
    public Task<Result<PagesView>> ContextPages(Uri api, PagesQuery query, CancellationToken cancellationToken) =>
        Get<PagesView>(api, ContextRoutes.Pages(query), cancellationToken);
}

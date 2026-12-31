using IndexConceptsView = Aw.Sindri.Contracts.Sources.IndexConceptsView;
namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The answer to GET /sindri/index/status: one row per record feed of the approved profile, in source order (none without a feed), and where concept synthesis stands.</summary>
/// <param name="Sources">The rows.</param>
public sealed record IndexStatusView(IReadOnlyList<IndexSourceRow> Sources)
{
    public IndexConceptsView? Concepts { get; init; }
    public IndexStoreView? Store { get; init; }
}

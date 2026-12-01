namespace Aw.Sindri.Ui.Api.Context;

/// <summary>GET /sindri/context/search: the ranked full-text matches over the map, best first.</summary>
/// <param name="MapVersion">The map version searched.</param>
/// <param name="Total">How many items match (the hits may be fewer: the limit).</param>
/// <param name="Hits">The matches, best first.</param>
internal sealed record MapSearchView(string MapVersion, int Total, IReadOnlyList<MapSearchHitView> Hits);

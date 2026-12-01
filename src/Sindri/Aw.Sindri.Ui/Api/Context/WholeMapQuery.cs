namespace Aw.Sindri.Ui.Api.Context;

/// <summary>What GET /sindri/context/map/whole is asked (whole-map spec §2.1): the level of detail, one area to open, and the nodes to locate.</summary>
/// <param name="Detail">auto, nodes or areas; null leaves it to the server (auto).</param>
/// <param name="Area">One area's key to answer in full; null for the whole map.</param>
/// <param name="Locate">Node keys whose area the answer names.</param>
/// <param name="MapVersion">A retained map version, or null for the current one.</param>
/// <param name="Draft">Read the draft map.</param>
/// <param name="Repo">One repo to read; null for every repo.</param>
/// <param name="Concept">One concept's id to scope the map to ("other" for the unassigned nodes); null for today's whole map.</param>
/// <param name="PagesInNoConcept">Ask for the pages that relate to no concept, with their actions (pages spec §3.4).</param>
/// <param name="Page">Which page (1-based) of an opened area or of a concept's member list, 50 a page.</param>
/// <param name="ConceptTab">With a concept and no area: the tab of its member list (all, code, feature or record), or pages for the pages-only answer (#4643); null for the concept's whole map (#3674).</param>
internal sealed record WholeMapQuery(string? Detail, string? Area, IReadOnlyList<string> Locate, string? MapVersion, bool Draft, string? Repo = null, string? Concept = null, bool PagesInNoConcept = false, int Page = 1, string? ConceptTab = null);

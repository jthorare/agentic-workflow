namespace Aw.Sindri.Contracts.Context;

/// <summary>One core concept of the product (the concept band).</summary>
/// <param name="Id">The concept's id, a map key ("concept:self-scheduling"), stable across renames; the value of the map read's concept parameter.</param>
/// <param name="Name">The concept's name.</param>
/// <param name="Summary">One short summary.</param>
/// <param name="Size">What it holds.</param>
/// <param name="Source">derived (the model proposed it) or override (a person set it).</param>
/// <param name="Citations">The nodes the concept was derived from; absent when none is served.</param>
/// <param name="Pages">How many pages express the concept; null from a server that does not count them.</param>
/// <param name="SuggestedPages">The map keys of the concept's suggested pages, in section order, at most 200; null from a server that does not send them or when there are none.</param>
/// <param name="LastChanged">When the newest file of the concept changed; null from a server that does not send it (the row then shows no date).</param>
public sealed record ContextConcept(
    string Id,
    string Name,
    string Summary,
    ConceptSize Size,
    string Source = "derived",
    IReadOnlyList<ConceptCitation>? Citations = null,
    int? Pages = null,
    IReadOnlyList<string>? SuggestedPages = null,
    DateTimeOffset? LastChanged = null);

namespace Aw.Sindri.Contracts.Context;

/// <summary>The part of GET /sindri/context/query's answer the Context box reads: the anchors a question resolved to, and the ones it suggests.</summary>
/// <param name="Anchors">Anchors, as served.</param>
/// <param name="SuggestedAnchors">SuggestedAnchors, as served.</param>
public sealed record QueryAnchorsView(
    IReadOnlyList<string> Anchors,
    IReadOnlyList<string> SuggestedAnchors)
{
    /// <summary>The suggestions with their labels and kinds (#2809); null from a server that does not send them.</summary>
    public IReadOnlyList<QueryChoiceView>? Suggestions { get; init; }

    /// <summary>The answer's sections with their items (#2974); null from a server that does not send them.</summary>
    public IReadOnlyList<QuerySectionView>? Sections { get; init; }
}

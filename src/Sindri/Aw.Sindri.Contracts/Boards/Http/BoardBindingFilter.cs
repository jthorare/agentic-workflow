namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Optional structured card filter on a board column-to-workflow binding (issue 5248).</summary>
/// <param name="HasIssue">When set, requires the card to have (true) or lack (false) a tracker issue key.</param>
/// <param name="HasPr">When set, requires the card to have (true) or lack (false) a bound primary PR.</param>
/// <param name="IssueKeyPrefix">When set, requires `IssueKey` to start with this prefix (case-insensitive, e.g. 'BUG-' or 'ENG-').</param>
/// <param name="SourceKind">When set, requires the card's source kind to match (case-insensitive, e.g. 'linear', 'pr', 'manual').</param>
/// <param name="TitleContains">When set, requires `Title` to contain this text (case-insensitive).</param>
public sealed record BoardBindingFilter(
    bool? HasIssue = null,
    bool? HasPr = null,
    string? IssueKeyPrefix = null,
    string? SourceKind = null,
    string? TitleContains = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardBindingFilter(hidden)";
}

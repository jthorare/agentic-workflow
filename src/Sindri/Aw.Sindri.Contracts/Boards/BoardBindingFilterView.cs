namespace Aw.Sindri.Contracts.Boards;

/// <summary>Optional card filter on a board column-to-workflow binding.</summary>
public sealed record BoardBindingFilterView(
    bool? HasIssue = null,
    bool? HasPr = null,
    string? IssueKeyPrefix = null,
    string? SourceKind = null,
    string? TitleContains = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardBindingFilterView(hidden)";
}

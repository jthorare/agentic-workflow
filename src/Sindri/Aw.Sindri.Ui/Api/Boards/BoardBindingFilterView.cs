namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>Optional card filter on a board column-to-workflow binding.</summary>
internal sealed record BoardBindingFilterView(
    bool? HasIssue = null,
    bool? HasPr = null,
    string? IssueKeyPrefix = null,
    string? SourceKind = null,
    string? TitleContains = null);

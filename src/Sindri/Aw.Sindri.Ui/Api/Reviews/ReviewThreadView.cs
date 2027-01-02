namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>One review thread (file path and line are null for top-level PR review and issue comments).</summary>
internal sealed record ReviewThreadView(string Id, string? Path, int? Line, bool Resolved, bool Outdated, IReadOnlyList<ReviewCommentView> Comments)
{
    /// <summary>Whether <see cref="Line"/> counts in the old file.</summary>
    public bool OldSide { get; init; }
}

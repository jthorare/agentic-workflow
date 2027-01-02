namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One review thread (file path and line are null for top-level PR review and issue comments).</summary>
public sealed record ReviewThreadView(string Id, string? Path, int? Line, bool Resolved, bool Outdated, IReadOnlyList<ReviewCommentView> Comments);

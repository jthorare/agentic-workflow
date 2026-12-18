namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One conversation comment.</summary>
/// <param name="CommentKey">The comment's immutable forge id.</param>
/// <param name="Author">Who wrote it.</param>
/// <param name="CreatedAt">When.</param>
/// <param name="EditedAt">When it was last edited, or null.</param>
/// <param name="Body">Its untrusted text.</param>
public sealed record ObservedPullComment(long CommentKey, ObservedPullActor Author, DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, string Body);

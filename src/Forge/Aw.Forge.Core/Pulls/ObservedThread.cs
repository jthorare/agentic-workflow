namespace Aw.Forge.Core.Pulls;

/// <summary>One inline review thread, keyed by its root comment. Resolved and outdated are independent.</summary>
/// <param name="RootId">The root comment's immutable id.</param>
/// <param name="Resolved">Whether the thread is resolved.</param>
/// <param name="Outdated">Whether the code it points at has changed.</param>
/// <param name="Path">The file it is on.</param>
/// <param name="Line">The line it sits on now, else the one it was written on.</param>
/// <param name="OriginalCommit">The commit the root comment was written on.</param>
/// <param name="Author">Who wrote the root comment.</param>
/// <param name="CreatedAt">When the root comment was written.</param>
/// <param name="EditedAt">When the root comment was last edited, or null.</param>
/// <param name="ReplyIds">The reply comments' ids, oldest first.</param>
/// <param name="Body">The root comment's text: untrusted, for local classification only.</param>
/// <param name="BodyDigest">sha256 of the body.</param>
/// <param name="Url">Its link.</param>
public sealed record ObservedThread(
    long RootId,
    bool Resolved,
    bool Outdated,
    string? Path,
    int? Line,
    string? OriginalCommit,
    ObservedActor Author,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    IReadOnlyList<long> ReplyIds,
    string Body,
    string BodyDigest,
    string? Url);

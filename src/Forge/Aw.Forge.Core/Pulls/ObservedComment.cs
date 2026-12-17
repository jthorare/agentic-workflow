namespace Aw.Forge.Core.Pulls;

/// <summary>One conversation comment (not on a line).</summary>
/// <param name="Id">The comment's immutable id.</param>
/// <param name="Author">Who wrote it.</param>
/// <param name="CreatedAt">When it was written.</param>
/// <param name="EditedAt">When it was last edited, or null.</param>
/// <param name="Body">Its text: untrusted, for local classification only.</param>
/// <param name="BodyDigest">sha256 of the body.</param>
/// <param name="Url">Its link.</param>
public sealed record ObservedComment(
    long Id,
    ObservedActor Author,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    string Body,
    string BodyDigest,
    string? Url);

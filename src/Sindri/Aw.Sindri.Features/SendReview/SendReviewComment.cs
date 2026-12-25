namespace Aw.Sindri.Features.SendReview;

/// <summary>A comment on one line of the head's version of a file.</summary>
/// <param name="Path">The file.</param>
/// <param name="Line">The line, 1 or more.</param>
/// <param name="Body">The person's text.</param>
public sealed record SendReviewComment(string Path, int Line, string Body);

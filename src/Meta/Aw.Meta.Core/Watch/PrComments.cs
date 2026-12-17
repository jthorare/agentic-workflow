namespace Aw.Meta.Core.Watch;

/// <summary>A pull request's conversation comments at one poll (#4953): the ones on its main thread, not reviews or inline threads.</summary>
/// <param name="Count">How many comments the thread holds, the team's own included.</param>
/// <param name="Author">The login of the newest comment somebody else wrote; null when there is none.</param>
/// <param name="At">When that comment was created; null when there is none. A comment by the account gh runs as never moves this.</param>
public sealed record PrComments(int Count, string? Author, DateTimeOffset? At);

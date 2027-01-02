namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One comment of a thread.</summary>
public sealed record ReviewCommentView(string Author, string Body, DateTimeOffset At);

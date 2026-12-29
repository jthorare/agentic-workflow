namespace Aw.Sindri.Core.Forge;

/// <summary>A reply under an inline thread. Every text in it is untrusted.</summary>
/// <param name="Author">The author's login.</param>
/// <param name="Body">The text.</param>
/// <param name="CreatedAt">When it was written.</param>
public sealed record PullThreadReply(string Author, string Body, DateTimeOffset CreatedAt);

namespace Aw.Forge.Core.Pulls;

/// <summary>A reply under an inline thread. The author and the body are untrusted text.</summary>
/// <param name="Author">The author's login.</param>
/// <param name="Body">The text.</param>
/// <param name="CreatedAt">When it was written.</param>
public sealed record ForgeReply(string Author, string Body, DateTimeOffset CreatedAt);

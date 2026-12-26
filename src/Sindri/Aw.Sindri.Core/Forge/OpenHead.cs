namespace Aw.Sindri.Core.Forge;

/// <summary>An open pull request as the list of a repository names it (<see cref="IPullRequests.OpenHeads"/>).</summary>
/// <param name="Number">Its number.</param>
/// <param name="HeadRef">The head branch's name. Untrusted text.</param>
/// <param name="HeadRepo">The repository the head branch lives in as "owner/name"; null when the forge can't name it.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="OpenedAt">When it was opened, or null where the port does not read it.</param>
public sealed record OpenHead(int Number, string HeadRef, string? HeadRepo, bool Draft, DateTimeOffset? OpenedAt);

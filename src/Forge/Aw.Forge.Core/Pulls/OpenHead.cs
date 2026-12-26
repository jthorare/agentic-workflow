using Aw.Forge.Core.Refs;

namespace Aw.Forge.Core.Pulls;

/// <summary>An open pull request as the list of a repository names it.</summary>
/// <param name="Ref">The pull request.</param>
/// <param name="HeadRef">The head branch's name.</param>
/// <param name="HeadRepo">The repository the head branch lives in as "owner/name"; null when the forge can't name it.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="OpenedAt">When it was opened, or null where the adapter does not say.</param>
public sealed record OpenHead(ForgeRef Ref, string HeadRef, string? HeadRepo, bool Draft, DateTimeOffset? OpenedAt);

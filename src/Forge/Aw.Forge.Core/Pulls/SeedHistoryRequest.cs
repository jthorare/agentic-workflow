using Aw.Forge.Core.Refs;

namespace Aw.Forge.Core.Pulls;

/// <summary>Sets the commits of a branch, with their checks, in a fake or file forge.</summary>
/// <param name="Repo">The repository.</param>
/// <param name="Branch">The branch.</param>
/// <param name="Commits">The commits, newest first.</param>
public sealed record SeedHistoryRequest(ForgeRepo Repo, string Branch, IReadOnlyList<CommitChecks> Commits);

using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Core.Facade;

/// <summary>
/// Whether a repo's stored index was built under other indexing rules than the current build would use (issue 5614): the structure
/// stamp is the parser versions plus the settings that shape stored rows. A new parser version, with no new commit, changes it.
/// </summary>
/// <param name="Repo">The repo.</param>
/// <param name="Changed">True when the index exists and its stored structure stamp differs from <paramref name="Current"/>, or it holds none. False for a matching stamp, and for a missing or damaged index: those rebuild on their own, because no commit is recorded.</param>
/// <param name="Stored">The stamp the index was built with, or null when the index is missing, damaged or holds no structure stamp.</param>
/// <param name="Current">The stamp a build of this repo would write now.</param>
public sealed record StructureStampCheck(RepoName Repo, bool Changed, string? Stored, string Current);

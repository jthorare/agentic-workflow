using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Control;

/// <summary>
/// Which profile repo a directory belongs to (port; API spec §3.1): the CLI's X-Sindri-Repo. A linked worktree resolves to
/// its repository through the git folder they share, when that folder points back at the worktree, and a clove clone through
/// its place below '&lt;repo&gt;.clove'. Real paths are compared (with '~' expanded), and the longest containing entry wins
/// (<see cref="RepoScope.Longest"/>).
/// </summary>
public interface IRepoLocator
{
    /// <summary>The repo <paramref name="directory"/> belongs to.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="repos">The approved profile's repo entries.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The repo's name, or null outside git or outside every repo entry.</returns>
    public ValueTask<RepoName?> Locate(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken);

    /// <summary>Where <paramref name="directory"/> sits for 'repo status': its repository's top level, and the entry (if any) whose real path is that top level or its main checkout.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="repos">The profile's repo entries.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The placement, or null outside git (or without git, or when git doesn't answer in time).</returns>
    public ValueTask<RepoPlacement?> Place(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken);

    /// <summary><paramref name="path"/> with '~' expanded and links followed, the form <see cref="Locate"/> matches on.</summary>
    /// <param name="path">A path as a profile or a process writes it.</param>
    /// <returns>The resolved path, or <paramref name="path"/> as written when it can't be read.</returns>
    public string Real(string path);
}

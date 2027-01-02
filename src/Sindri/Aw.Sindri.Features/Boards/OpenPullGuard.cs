using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether an open pull request comes from a worktree, by the forge's list of each repo's open ones, read once a pass.</summary>
/// <param name="read">Each repo's list, or why there is none.</param>
internal sealed class OpenPullGuard(IReadOnlyDictionary<string, Result<RepoHeads?>> read)
{
    /// <summary>The open pull request that keeps a tree. Without an answer nobody knows, so that keeps it too.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="branch">The branch it is on, or null.</param>
    /// <param name="published">The branches of origin that sit on its HEAD; null when git can't say.</param>
    /// <returns>The reason, or null when no open pull request comes from it.</returns>
    internal string? Holds(CardWorktree tree, string? branch, IReadOnlyList<string>? published)
    {
        if (tree.Slug is not { } slug)
        {
            return null;   // a checkout without an origin has no pull requests
        }

        if (published is null)
        {
            return "git can't say which branches of origin it is on";
        }

        if (!read.TryGetValue(slug, out var listed) || listed.IsError || listed.Value is not { CutOff: false } repo)
        {
            return $"Sindri can't read the open pull requests of {slug}";
        }

        // why not the shared ones: every tree without work of its own sits on a commit of them, and a release's pull request comes from them.
        // why the made branch too: an agent that switched away may have left a pull request on it
        var names = published.Append(branch).Append(tree.Tree.Branch).Append(tree.Launch is { } launch ? Core.Launch.LaunchFolders.Branch(launch) : null)
            .Except(BranchPulls.Shared, StringComparer.Ordinal)
            .Where(n => !string.Equals(n, repo.Usual, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);

        // why an unknown head repo counts: it may be this one
        var ours = repo.Heads.Where(h => h.HeadRepo is null || string.Equals(h.HeadRepo, repo.Repo, StringComparison.OrdinalIgnoreCase));
        return ours.FirstOrDefault(h => names.Contains(h.HeadRef)) is { } open
            ? string.Create(CultureInfo.InvariantCulture, $"its pull request {repo.Repo}#{open.Number} is open")
            : null;
    }
}

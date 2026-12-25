namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Which files git ignores in a worktree are worth more than the folder they are in (issue 5849). Neither 'git status' nor 'git worktree remove' says anything about them, so a remove would delete an agent's report or a '.env' without a word.
/// Every remove nobody asked for by the tree's name checks this first: 'board_settle' and 'sindri worktree sweep'.
/// </summary>
public static class IgnoredFiles
{
    private const int MaxNamed = 5;

    // what a build, an install or a test run makes again
    private static readonly HashSet<string> _buildFolders = new(StringComparer.Ordinal)
    {
        "bin", "obj", "artifacts", "node_modules", "dist", "dev-dist", "build", "coverage", "TestResults", ".next", ".turbo", ".rollup.cache", "__pycache__", ".venv",
    };

    // what Sindri's launch, husky and Serena write into every checkout
    private static readonly string[] _written = [".codex/hooks.json", ".cursor/cli.json", ".husky/_/", ".serena/cache/", ".serena/logs/"];

    /// <summary>Why the tree at <paramref name="path"/> must stay: it names the tree and up to five of the files.</summary>
    /// <param name="inspector">Lists what git ignores.</param>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>Null when a remove deletes nothing worth keeping.</returns>
    public static async ValueTask<string?> KeptFor(IWorktreeInspector inspector, string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inspector);
        if (await inspector.Ignored(path, cancellationToken).ConfigureAwait(false) is not { } ignored)
        {
            return $"the files git ignores in {path} can't be listed";
        }

        var worth = Worth(ignored);
        return worth.Count == 0 ? null : $"{path} holds ignored files that a remove would delete: {string.Join(", ", worth.Take(MaxNamed))}{(worth.Count > MaxNamed ? ", …" : string.Empty)}";
    }

    private static IReadOnlyList<string> Worth(IReadOnlyList<string> ignored) => [.. ignored.Where(static path => !MadeAgain(path))];

    private static bool MadeAgain(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Any(_buildFolders.Contains)
            || _written.Any(w => path.StartsWith(w, StringComparison.Ordinal))
            || parts is [.., ".DS_Store"]
            || path.EndsWith(".tsbuildinfo", StringComparison.Ordinal);
    }
}

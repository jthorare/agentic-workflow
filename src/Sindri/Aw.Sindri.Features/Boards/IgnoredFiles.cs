namespace Aw.Sindri.Features.Boards;

/// <summary>Which files git ignores in a card's worktree are worth more than the folder they are in (issue 5849). Neither 'git status' nor 'git worktree remove' says anything about them, so a remove would delete an agent's report or a '.env' without a word.</summary>
internal static class IgnoredFiles
{
    // what a build, an install or a test run makes again
    private static readonly HashSet<string> _buildFolders = new(StringComparer.Ordinal)
    {
        "bin", "obj", "artifacts", "node_modules", "dist", "dev-dist", "build", "coverage", "TestResults", ".next", ".turbo", ".rollup.cache", "__pycache__", ".venv",
    };

    // what Sindri's launch, husky and Serena write into every checkout
    private static readonly string[] _written = [".codex/hooks.json", ".cursor/cli.json", ".husky/_/", ".serena/cache/", ".serena/logs/"];

    /// <summary>The ones a remove must not delete.</summary>
    /// <param name="ignored">What git ignores in the tree, relative to it; a folder ends with '/'.</param>
    /// <returns>Every path that is in no build folder and is not a file a tool writes by itself.</returns>
    internal static IReadOnlyList<string> Worth(IReadOnlyList<string> ignored) => [.. ignored.Where(static path => !MadeAgain(path))];

    private static bool MadeAgain(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Any(_buildFolders.Contains)
            || _written.Any(w => path.StartsWith(w, StringComparison.Ordinal))
            || parts is [.., ".DS_Store"]
            || path.EndsWith(".tsbuildinfo", StringComparison.Ordinal);
    }
}

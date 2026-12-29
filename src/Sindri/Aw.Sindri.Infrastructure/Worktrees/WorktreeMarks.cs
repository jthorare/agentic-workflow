using System.Globalization;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// What a worktree's stamp is made of, read from git's own files with no git process: HEAD, what its branch points at, the index time and the folder time. While these are the same, git's answer is the same.
/// Null when they can't be read this way (no '.git', a branch with no commit, refs kept in a reftable): then only git knows.
/// </summary>
internal static class WorktreeMarks
{
    private const string Symbolic = "ref: ";

    internal static string? Read(string path)
    {
        try
        {
            if (GitFolder(path) is not { } git)
            {
                return null;
            }

            var head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
            return Target(git, head) is { } target
                ? string.Create(CultureInfo.InvariantCulture, $"{head}|{target}|{Ticks(Path.Combine(git, "index"))}|{Directory.GetLastWriteTimeUtc(path).Ticks}")
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The tree's own git folder: '.git' of a main checkout, or the folder the '.git' file of a linked one names.</summary>
    private static string? GitFolder(string path)
    {
        const string Pointer = "gitdir: ";
        var git = Path.Combine(path, ".git");
        if (Directory.Exists(git))
        {
            return git;
        }

        return File.Exists(git) && File.ReadAllText(git).Trim() is { } text && text.StartsWith(Pointer, StringComparison.Ordinal)
            ? Path.GetFullPath(Path.Combine(path, text[Pointer.Length..]))
            : null;
    }

    /// <summary>What HEAD's branch points at: the commit in its loose ref file, or the state of packed-refs when it has none. A detached HEAD names its commit itself.</summary>
    private static string? Target(string git, string head)
    {
        if (!head.StartsWith(Symbolic, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var name = head[Symbolic.Length..];
        if (!name.StartsWith("refs/heads/", StringComparison.Ordinal) || name.Contains("..", StringComparison.Ordinal))
        {
            return null;   // a tree's own refs (refs/bisect, refs/worktree) are not in the shared folder
        }

        var pointer = Path.Combine(git, "commondir");   // a linked tree's branches are in the main checkout's git folder
        var shared = File.Exists(pointer) ? Path.GetFullPath(Path.Combine(git, File.ReadAllText(pointer).Trim())) : git;
        var loose = Path.Combine(shared, name);
        if (File.Exists(loose))
        {
            var commit = File.ReadAllText(loose).Trim();
            return commit.StartsWith(Symbolic, StringComparison.Ordinal) ? null : commit;
        }

        var packed = new FileInfo(Path.Combine(shared, "packed-refs"));
        return packed.Exists ? string.Create(CultureInfo.InvariantCulture, $"{packed.LastWriteTimeUtc.Ticks}:{packed.Length}") : null;
    }

    private static long Ticks(string file) => File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks : 0;
}

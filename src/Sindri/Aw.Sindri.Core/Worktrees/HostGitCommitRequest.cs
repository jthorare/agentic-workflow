using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>What <see cref="IHostGitCommit.Commit"/> is asked for.</summary>
/// <param name="Worktree">The launch's own worktree, as the launch record has it (never a path the session sent).</param>
/// <param name="Message">The commit message; it goes to git on stdin.</param>
/// <param name="Paths">The worktree-relative paths to commit; at least one.</param>
public sealed record HostGitCommitRequest(string Worktree, string Message, IReadOnlyList<string> Paths)
{
    private const int MaxMessage = 64 * 1024;

    // A trailer only Sindri or a person writes: a session can't claim a sign-off or a Sindri stamp.
    private static readonly string[] _forged = ["sindri-", "signed-off-by"];

    /// <summary>Checks the request without touching the disk.</summary>
    /// <returns>SND-WT-001 naming the first problem, or null.</returns>
    public Error? Validate()
    {
        if (!Worktree.StartsWith('/') || Worktree.Split('/').Any(static s => string.Equals(s, ".", StringComparison.Ordinal) || string.Equals(s, "..", StringComparison.Ordinal)))
        {
            return Invalid("the worktree must be an absolute path with no '.' or '..' part");
        }

        return MessageProblem(Message) ?? (Paths.Count == 0 || Paths.Any(static p => !IsRelative(p))
            ? Invalid("name at least one path, each relative to the worktree, with no '..' part, not starting with '-' or ':', and not inside .git")
            : null);
    }

    private static Error? MessageProblem(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessage || message.Any(static c => char.IsControl(c) && c is not ('\n' or '\t')))
        {
            return Invalid("the message must be text of 1 to 65536 characters with no control characters but newline and tab");
        }

        return ForgedTrailer(message) is { } trailer ? Invalid($"the message carries a '{trailer}' trailer, which only Sindri or a person may write") : null;
    }

    private static string? ForgedTrailer(string message)
    {
        foreach (var line in message.Split('\n'))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var key = line[..colon].Trim();
            if (!key.Contains(' ', StringComparison.Ordinal) && _forged.Any(f => key.StartsWith(f, StringComparison.OrdinalIgnoreCase)))
            {
                return key;
            }
        }

        return null;
    }

    private static bool IsRelative(string path) =>
        path.Length > 0 && path[0] is not ('/' or '-' or ':') && !path.Any(char.IsControl)
        && !path.Split('/').Any(static s => string.Equals(s, "..", StringComparison.Ordinal) || string.Equals(s, ".git", StringComparison.OrdinalIgnoreCase));

    private static Error Invalid(string reason) => SindriErrors.WorktreeInvalid.With(reason);
}

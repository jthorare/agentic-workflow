using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>The pure rules for a worktree's branch and folder name, and the quota. git's own 'check-ref-format' runs on top of these (<see cref="IWorktreeInspector.IsBranchName"/>).</summary>
public static class WorktreeNames
{
    /// <summary>How many worktrees one session may hold at once; a record whose folder is gone does not count.</summary>
    public const int PerSessionCap = 3;

    /// <summary>How many tracked worktrees one repo may hold at once, whoever made them; a record whose folder is gone does not count.</summary>
    public const int PerRepoCap = 64;

    private const int MaxBranch = 200;

    private const int MaxSlug = 100;

    private const int HashLength = 8;

    private const string Forbidden = "~^:?*[\\";

    private static readonly string[] _refParts = ["origin/", "refs/", "heads/", "remotes/", "tags/"];

    /// <summary>The names git reads from one worktree's own git dir, '@' for HEAD included: in the profile's checkout they are another commit than in the caller's worktree.</summary>
    private static readonly string[] _perWorktree = ["HEAD", "@", "ORIG_HEAD", "FETCH_HEAD", "MERGE_HEAD", "CHERRY_PICK_HEAD", "REVERT_HEAD", "REBASE_HEAD", "BISECT_HEAD"];

    /// <summary>Checks a branch name without git: no leading '-', no '..', no '@{', no spaces or control characters, none of '~^:?*[\', no empty part, no trailing '/', '.' or '.lock'.
    /// And no name git could read as another ref: none that starts with 'origin/', 'refs/', 'heads/', 'remotes/' or 'tags/', and not 'HEAD' or '@' (any letter case: some file systems fold it).</summary>
    /// <param name="branch">The name.</param>
    /// <returns>SND-WT-001 naming the problem, or null.</returns>
    public static Error? CheckBranch(string branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        var bad = ShapeProblem(branch) ?? RefProblem(branch);
        return bad is null ? null : SindriErrors.WorktreeInvalid.With(bad);
    }

    /// <summary>
    /// Checks the base a create names ('--base'; a commit sha, a branch, 'origin/&lt;branch&gt;', a tag) without git: 1 to 200 characters, no leading '-' (git would read it as an option), no spaces or
    /// control characters, and none of '..', '@{' and ':' (a range, a reflog entry or a path in a tree is not one commit to start from). Nor HEAD, '@' or another name each worktree has its own of, with or without a suffix such as '~2' and in any letter
    /// case (some file systems fold it): git resolves the base in the profile's checkout, not in the caller's worktree. 'origin/HEAD' and a branch such as 'feature/head' pass. git resolves it afterwards.
    /// </summary>
    /// <param name="reference">The base as the caller wrote it.</param>
    /// <returns>SND-WT-001 naming the problem, or null.</returns>
    public static Error? CheckBase(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var bad = reference switch
        {
            { Length: 0 } or { Length: > MaxBranch } => "a base is 1 to 200 characters",
            _ when reference.StartsWith('-') => "a base may not start with '-'",
            _ when reference.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c)) => "a base may not hold spaces or control characters",
            _ when IsPerWorktree(reference) => $"'{reference}' would be read in the repo's main checkout, not in your worktree: pass the commit itself, --base \"$(git rev-parse HEAD)\" (git rev-parse turns any ref into its sha)",
            _ when reference.Contains("..", StringComparison.Ordinal) || reference.Contains("@{", StringComparison.Ordinal) || reference.Contains(':', StringComparison.Ordinal) => "a base names one commit: it may not hold '..', '@{' or ':'",
            _ => null,
        };
        return bad is null ? null : SindriErrors.WorktreeInvalid.With(bad);
    }

    /// <summary>Whether the part of <paramref name="reference"/> before its first '~', '^' or '@{' is a per-worktree name; nothing before '@{' is HEAD's own reflog.</summary>
    private static bool IsPerWorktree(string reference)
    {
        var suffix = reference.AsSpan().IndexOfAny('~', '^');
        var name = suffix < 0 ? reference : reference[..suffix];
        var reflog = name.IndexOf("@{", StringComparison.Ordinal);
        name = reflog < 0 ? name : name[..reflog];
        return reflog == 0 || _perWorktree.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    private static string? ShapeProblem(string branch) => branch switch
    {
        { Length: 0 } or { Length: > MaxBranch } => "a branch name is 1 to 200 characters",
        _ when branch.StartsWith('-') => "a branch name may not start with '-'",
        _ when branch.Contains("..", StringComparison.Ordinal) || branch.Contains("@{", StringComparison.Ordinal) || branch.Contains("//", StringComparison.Ordinal) => "a branch name may not hold '..', '@{' or '//'",
        _ when branch.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || Forbidden.Contains(c, StringComparison.Ordinal)) => "a branch name may not hold spaces, control characters or any of ~ ^ : ? * [ \\",
        _ when branch.StartsWith('/') || branch.EndsWith('/') || branch.EndsWith('.') || branch.EndsWith(".lock", StringComparison.Ordinal) || branch.Split('/').Any(static p => p.StartsWith('.')) => "a branch name may not start or end with '/', end with '.' or '.lock', or have a part that starts with '.'",
        _ => null,
    };

    private static string? RefProblem(string branch) => branch switch
    {
        _ when string.Equals(branch, "HEAD", StringComparison.OrdinalIgnoreCase) || string.Equals(branch, "@", StringComparison.Ordinal) => "a branch may not be named 'HEAD' or '@'",
        _ when _refParts.Any(part => branch.StartsWith(part, StringComparison.OrdinalIgnoreCase)) => "a branch name may not start with 'origin/', 'refs/', 'heads/', 'remotes/' or 'tags/': git would read it as another ref",
        _ => null,
    };

    /// <summary><see cref="CheckBranch"/> for the branch of a new worktree, which may not be a workflow run's ('wf/…').</summary>
    /// <param name="branch">The branch name.</param>
    /// <returns>Null when a worktree may be made on it.</returns>
    public static Error? CheckNewBranch(string branch) => CheckBranch(branch) ?? RunBranchProblem(branch);

    // why: a step's tree is in no record, so an ask that matched its folder and head would record it as the caller's, and they could remove it under the running step (issue 6354)
    private static Error? RunBranchProblem(string branch) => branch.StartsWith("wf/", StringComparison.OrdinalIgnoreCase)
        ? SindriErrors.WorktreeInvalid.With($"'{branch}' is a workflow run's branch: Sindri makes that worktree for the run, and it stays the run's (fix: to work from it, pick another branch name and pass --base {branch})")
        : null;

    /// <summary>The folder name for a branch, and an optional issue key: lower-case, only a-z, 0-9, '.', '_' and '-', never starting with '.' or '-'.</summary>
    /// <param name="branch">The branch name.</param>
    /// <param name="issue">The issue key, or null.</param>
    /// <returns>The folder name, at most 100 characters: a longer one is cut and ends in part of a hash of the whole name; 'worktree' when nothing is left.</returns>
    public static string Slug(string branch, string? issue = null)
    {
        ArgumentNullException.ThrowIfNull(branch);
        var text = string.IsNullOrWhiteSpace(issue) ? branch : issue + "-" + branch;
        var chars = text.ToLowerInvariant().Select(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' ? c : '-').ToArray();
        var slug = new string(chars).TrimStart('-', '.').TrimEnd('-', '.');
        if (slug.Length == 0)
        {
            return "worktree";
        }

        // why: two names that differ only past the cut would get one folder, and a step's folder would be the one its own branch names (issue 6354). The end comes from the whole name.
        return slug.Length <= MaxSlug ? slug : slug[..(MaxSlug - HashLength - 1)].TrimEnd('-', '.') + "-" + Hash(issue + "\n" + branch)[..HashLength];
    }

    /// <summary>The id of a path: 'wt_' and the first 12 hex digits of its SHA-256, so the same path always has the same id.</summary>
    /// <param name="path">The worktree path.</param>
    /// <returns>The id.</returns>
    public static string IdOf(string path) => "wt_" + Hash(path)[..12];

    /// <summary>Whether a call names a path instead of a worktree id (a release takes only ids).</summary>
    /// <param name="idOrPath">What the caller sent.</param>
    /// <returns>True for anything with a '/' or '.', or that does not start with 'wt_'.</returns>
    public static bool LooksLikePath(string idOrPath)
    {
        ArgumentNullException.ThrowIfNull(idOrPath);
        return !idOrPath.StartsWith("wt_", StringComparison.Ordinal) || idOrPath.Any(static c => !char.IsAsciiLetterOrDigit(c) && c != '_');
    }

    private static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

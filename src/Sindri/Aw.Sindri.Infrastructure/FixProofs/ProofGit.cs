using System.Text.RegularExpressions;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// <see cref="IProofGit"/> from git on this computer. A commit is the repo's own when a branch of the repo's own remote has it, or when git's log of this repo says that it was committed or merged here.
/// Any other commit may come from a fork. The author's name counts for nothing. A commit that was amended, rebased or picked counts again once it is pushed.
/// </summary>
internal sealed partial class ProofGit : IProofGit
{
    private const int Most = 1000;
    private static readonly TimeSpan _checkoutTimeout = TimeSpan.FromMinutes(2);

    public async ValueTask<(string? Commit, string? Doubt)> Origin(string root, string worktree, CancellationToken cancellationToken)
    {
        if (await Git(worktree, cancellationToken, "rev-parse", "--verify", "--quiet", "HEAD^{commit}").ConfigureAwait(false) is not [{ Length: 40 } commit])
        {
            return (null, "git can't read this worktree's commit");
        }

        var source = await HistoryRepo(root, worktree, cancellationToken).ConfigureAwait(false);
        var (remote, unclear) = await Remote(source, cancellationToken).ConfigureAwait(false);
        return (commit, unclear ?? await Foreign(source, commit, remote, cancellationToken).ConfigureAwait(false));
    }

    // A local clone borrows objects without creating branches or taking the card's working files.
    public bool Checkout(string repo, string commit, string folder, CancellationToken cancellationToken)
    {
        var git = new ProcessToolRunner();
        bool Run(params string[] args) =>
            git.Run("git", ["--no-replace-objects", "-c", "core.hooksPath=/dev/null", .. args],
                _checkoutTimeout, options: null, cancellationToken) is { Outcome: ToolOutcome.Exited, ExitCode: 0 };

        return commit.Length is 40 or 64 && commit.All(char.IsAsciiHexDigit)
            && Run("clone", "--local", "--shared", "--no-checkout", "--", repo, folder)
            && Run("-C", folder, "checkout", "--detach", commit, "--");
    }

    // A private proof clone (WorkshopProofApps) borrows objects from root without sharing its git common dir, remotes or reflogs; check the commit against root there.
    private static async Task<string> HistoryRepo(string root, string worktree, CancellationToken ct)
    {
        if (string.Equals(worktree, root, StringComparison.Ordinal))
        {
            return worktree;
        }

        var treeDir = await CommonDir(worktree, ct).ConfigureAwait(false);
        var rootDir = await CommonDir(root, ct).ConfigureAwait(false);
        return treeDir is not null && string.Equals(treeDir, rootDir, StringComparison.Ordinal) ? worktree : root;
    }

    private static async Task<string?> CommonDir(string folder, CancellationToken ct) =>
        await Git(folder, ct, "rev-parse", "--path-format=absolute", "--git-common-dir").ConfigureAwait(false) is [var dir] ? dir : null;

    // The repo's own remote: the only one, or 'origin'. A repo without any has only its own commits.
    private static async Task<(string? Name, string? Unclear)> Remote(string worktree, CancellationToken ct)
    {
        if (await Git(worktree, ct, "remote").ConfigureAwait(false) is not { } remotes)
        {
            return (null, "git can't list the repo's remotes");
        }

        if (remotes.Count == 0)
        {
            return (null, null);
        }

        var own = OwnRemote(remotes);
        if (own is null || await Git(worktree, ct, "remote", "get-url", "--", own).ConfigureAwait(false) is not [var url] || GitForgeRepos.Parse(url) is null)
        {
            return (null, "Sindri can't tell which remote is the repo's own");
        }

        var (fetched, failed) = await Config(worktree, ct).ConfigureAwait(false);
        if (fetched is null)
        {
            return (null, failed);
        }

        return OnlyHeads(fetched, own)
            ? (own, null)
            : (null, $"the remote '{own}' also fetches what isn't a branch of the repo");   // such as every pull request, a fork's too
    }

    private static async Task<(IReadOnlyList<string>? Lines, string? Failed)> Config(string worktree, CancellationToken ct)
    {
        var run = await GitProcess.Run(worktree, ["--no-replace-objects", "config", "--get-regexp", @"^remote\..*\.fetch$"], ct, hardened: true).ConfigureAwait(false);
        return ParseConfig(run.Exit, run.Output);
    }

    internal static (IReadOnlyList<string>? Lines, string? Failed) ParseConfig(int exit, string output) => exit switch
    {
        0 => (output.Split('\n', StringSplitOptions.RemoveEmptyEntries), null),
        1 => ([], null),
        _ => (null, "git can't read the repo's remotes"),
    };

    private static string? OwnRemote(IReadOnlyList<string> remotes)
    {
        var own = remotes.Count == 1 ? remotes[0] : remotes.FirstOrDefault(static r => string.Equals(r, "origin", StringComparison.Ordinal));
        return own is not null && Plain.IsMatch(own) ? own : null;
    }

    private static bool OnlyHeads(IReadOnlyList<string> fetched, string own)
    {
        var target = $"refs/remotes/{own}/";
        return fetched.Where(line => Destination(line) is { } destination && Covers(destination, target))
            .All(line => line.StartsWith($"remote.{own}.fetch ", StringComparison.Ordinal) && Heads.IsMatch(line) && Destination(line)?.StartsWith(target, StringComparison.Ordinal) is true);
    }

    private static string? Destination(string line)
    {
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0)
        {
            return null;
        }

        var value = line[(space + 1)..];
        var colon = value.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? null : value[(colon + 1)..];
    }

    private static bool Covers(string destination, string target)
    {
        if (destination.StartsWith(target, StringComparison.Ordinal))
        {
            return true;
        }

        var star = destination.IndexOf('*', StringComparison.Ordinal);
        return star >= 0 && target.StartsWith(destination[..star], StringComparison.Ordinal);
    }

    private static async Task<string?> Foreign(string worktree, string commit, string? remote, CancellationToken ct)
    {
        string[] pushed = remote is null ? [] : ["--not", $"--remotes={remote}"];
        var rest = await Git(worktree, ct, ["rev-list", $"--max-count={Most}", commit, .. pushed, "--"]).ConfigureAwait(false);
        if (rest is null or { Count: Most })
        {
            return "git can't say where its commits come from";
        }

        if (rest.Count == 0)
        {
            return null;
        }

        var log = await Git(worktree, ct, "log", "--walk-reflogs", "--format=%H %gs", "--branches", "HEAD", "--").ConfigureAwait(false) ?? [];
        var made = log.Where(static line => Made.IsMatch(line)).Select(static line => line[..40]).ToHashSet(StringComparer.Ordinal);
        return rest.FirstOrDefault(c => !made.Contains(c)) is { } other ? $"commit {other[..10]} is on no branch of the repo's own remote and wasn't made here, so it may come from a fork" : null;
    }

    private static async Task<IReadOnlyList<string>?> Git(string worktree, CancellationToken ct, params string[] args)
    {
        var run = await GitProcess.Run(worktree, ["--no-replace-objects", .. args], ct, hardened: true).ConfigureAwait(false);
        return run.Exit == 0 ? run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries) : null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.-]*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Plain { get; }

    [GeneratedRegex(@"^\S+ \+?refs/heads/[^:]+:", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Heads { get; }

    [GeneratedRegex(@"^[0-9a-f]{40} (commit(?: \((?:initial|merge)\))?: |merge [^:]+: Merge made by )", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Made { get; }
}

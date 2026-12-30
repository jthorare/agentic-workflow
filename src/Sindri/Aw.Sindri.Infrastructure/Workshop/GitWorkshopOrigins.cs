using System.Text.RegularExpressions;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Forge;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// <see cref="IWorkshopOrigins"/> from git on this computer. A commit is the repo's own when a branch of the repo's own remote has it, or when git's log of this repo says that it was committed or merged here.
/// Any other commit may come from a fork. The author's name counts for nothing. A commit that was amended, rebased or picked counts again once it is pushed.
/// </summary>
internal sealed partial class GitWorkshopOrigins : IWorkshopOrigins
{
    private const int Most = 1000;

    public async ValueTask<WorkshopOrigin> Of(string worktree, CancellationToken cancellationToken)
    {
        if (await Git(worktree, cancellationToken, "rev-parse", "--verify", "--quiet", "HEAD^{commit}").ConfigureAwait(false) is not [{ Length: 40 } commit])
        {
            return new WorkshopOrigin(Commit: null, "git can't read this worktree's commit");
        }

        var (remote, unclear) = await Remote(worktree, cancellationToken).ConfigureAwait(false);
        return new WorkshopOrigin(commit, unclear ?? await Foreign(worktree, commit, remote, cancellationToken).ConfigureAwait(false));
    }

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
        if (own is null || await Git(worktree, ct, "remote", "get-url", own).ConfigureAwait(false) is not [var url] || GitForgeRepos.Parse(url) is null)
        {
            return (null, "Sindri can't tell which remote is the repo's own");
        }

        var fetched = await Git(worktree, ct, "config", "--get-regexp", @"^remote\..*\.fetch$").ConfigureAwait(false) ?? [];
        return OnlyHeads(fetched, own)
            ? (own, null)
            : (null, $"the remote '{own}' also fetches what isn't a branch of the repo");   // such as every pull request, a fork's too
    }

    private static string? OwnRemote(IReadOnlyList<string> remotes)
    {
        var own = remotes.Count == 1 ? remotes[0] : remotes.FirstOrDefault(static r => string.Equals(r, "origin", StringComparison.Ordinal));
        return own is not null && Plain.IsMatch(own) ? own : null;
    }

    private static bool OnlyHeads(IReadOnlyList<string> fetched, string own) =>
        fetched.Where(line => line.Contains($":refs/remotes/{own}/", StringComparison.Ordinal))
            .All(line => line.StartsWith($"remote.{own}.fetch ", StringComparison.Ordinal) && Heads.IsMatch(line));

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

    [GeneratedRegex(@"^[\w.-]+$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Plain { get; }

    [GeneratedRegex(@"^\S+ \+?refs/heads/[^:]+:", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Heads { get; }

    [GeneratedRegex(@"^[0-9a-f]{40} (commit(?: \((?:initial|merge)\))?: |merge [^:]+: Merge made by )", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex Made { get; }
}

using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// Repo resolution through git (API spec §3.1): the main checkout is the parent of 'git rev-parse --path-format=absolute
/// --git-common-dir' (so a linked worktree, or a submodule, resolves to its repository), resolved to its real path, and
/// matched against the entries' real paths. A checkout no entry contains (a clove clone, a detached T3 tree) falls back to a unique matching origin remote; that match is advisory (anyone can set an origin), so it gates nothing the caller's own header does not. Outside git, without git, or when git doesn't answer within 5 s, there is no repo.
/// </summary>
internal sealed class GitRepoLocator : IRepoLocator
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    public async ValueTask<RepoName?> Locate(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (repos.Count == 0 || await CommonDir(directory, cancellationToken).ConfigureAwait(false) is not { } commonDir)
        {
            return null;
        }

        var real = repos.Select(r => r with { Path = RealPath.Of(r.Path) ?? r.Path }).ToList();   // a link loop: kept as written
        return await ByCheckout(directory, commonDir, real, cancellationToken).ConfigureAwait(false)
            ?? await ByOrigin(directory, repos, cancellationToken).ConfigureAwait(false);
    }

    // The main checkout is the common dir's parent. A worktree of a bare repo or of a separate-git-dir checkout has no such parent, so the common dir itself, then the primary worktree git names, are tried too.
    private static async Task<RepoName?> ByCheckout(string directory, string commonDir, List<RepoEntry> real, CancellationToken cancellationToken)
    {
        var checkout = Path.GetDirectoryName(commonDir.TrimEnd('/')) ?? "/";
        var common = RealPath.Of(commonDir) ?? commonDir;
        if ((RepoScope.Longest(RealPath.Of(checkout) ?? checkout, real) ?? RepoScope.Longest(common, real)) is { } found)
        {
            return found;
        }

        return await Primary(directory, cancellationToken).ConfigureAwait(false) is { } primary ? RepoScope.Longest(RealPath.Of(primary) ?? primary, real) : null;
    }

    public async ValueTask<RepoPlacement?> Place(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (await Git(directory, ["--show-toplevel", "--git-dir", "--git-common-dir"], cancellationToken).ConfigureAwait(false) is not { } answer
            || answer.Split('\n') is not [var top, var gitDir, var common])
        {
            return null;
        }

        var topReal = RealPath.Of(top) ?? top;
        var main = MainCheckout(topReal, gitDir, common);
        var name = repos
            .Where(r => (RealPath.Of(r.Path) ?? r.Path) is var real && (Same(real, topReal) || (main is not null && Same(real, main))) && RepoName.TryFrom(r.Name, out _))
            .Select(static r => (RepoName?)RepoName.From(r.Name))
            .FirstOrDefault();
        return new RepoPlacement(topReal, name ?? await Fallbacks(directory, topReal, repos, cancellationToken).ConfigureAwait(false));
    }

    // What a checkout no entry names directly may still be: a worktree of a profiled bare repo, or a clone with a unique origin.
    private static async Task<RepoName?> Fallbacks(string directory, string top, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (repos.Count > 0 && await CommonDir(directory, cancellationToken).ConfigureAwait(false) is { } commonDir
            && await ByCheckout(directory, commonDir, [.. repos.Select(r => r with { Path = RealPath.Of(r.Path) ?? r.Path })], cancellationToken).ConfigureAwait(false) is { } found)
        {
            return found;
        }

        return await ByOrigin(top, repos, cancellationToken).ConfigureAwait(false);
    }

    // A checkout no profiled path contains (a clove copy-on-write clone, a detached T3 tree) still names its repo through a unique matching origin remote.
    private static async Task<RepoName?> ByOrigin(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (repos.Count == 0 || await Origin(directory, cancellationToken).ConfigureAwait(false) is not { } remote)
        {
            return null;
        }

        var lookups = repos.Where(r => RepoName.TryFrom(r.Name, out _) && Directory.Exists(r.Path)).Select(async r => (Repo: r, Url: await ProfiledOrigin(r.Path, cancellationToken).ConfigureAwait(false)));
        var found = await Task.WhenAll(lookups).ConfigureAwait(false);
        return RepoScope.ByNormalizedRemote(remote, [.. found.Select(static f => (f.Repo, f.Url)).Where(static f => f.Url is not null).Select(static f => (RepoName.From(f.Repo.Name), f.Url ?? string.Empty))]);
    }

    // A profiled repo's origin changes rarely and each lookup spawns git, so the answer is kept for a minute; a miss (no origin, or a git failure or timeout, which look the same here) is remembered for only 5 seconds so one bad read never hides the repo for a minute.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset At, string? Url)> _origins = new(StringComparer.Ordinal);
    private static readonly TimeSpan _originTtl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan _originMissTtl = TimeSpan.FromSeconds(5);

    private static async Task<string?> ProfiledOrigin(string path, CancellationToken cancellationToken)
    {
        if (_origins.TryGetValue(path, out var hit) && DateTimeOffset.UtcNow - hit.At < (hit.Url is null ? _originMissTtl : _originTtl))
        {
            return hit.Url;
        }

        var url = await Origin(path, cancellationToken).ConfigureAwait(false);
        _origins[path] = (DateTimeOffset.UtcNow, url);
        return url;
    }

    private static Task<string?> Origin(string directory, CancellationToken cancellationToken) => Run(directory, ["remote", "get-url", "origin"], cancellationToken);

    // The first entry of 'git worktree list --porcelain' is the main worktree (the bare repo itself for a bare one).
    private static async Task<string?> Primary(string directory, CancellationToken cancellationToken)
    {
        var list = await Run(directory, ["worktree", "list", "--porcelain"], cancellationToken).ConfigureAwait(false);
        var first = list?.Split('\n').FirstOrDefault(static l => l.StartsWith("worktree ", StringComparison.Ordinal));
        return first?["worktree ".Length..].Trim();
    }

    private static bool Same(string a, string b) => string.Equals(a.TrimEnd('/'), b.TrimEnd('/'), StringComparison.Ordinal);

    /// <summary>
    /// The main checkout of the repository at <paramref name="top"/>. A main checkout's git dir is its common dir (a separate git dir or a submodule included). A linked worktree's main checkout
    /// is the common dir's parent only when <c lang="text">.git</c> there is the common dir itself; a worktree of a bare repo, of a separate-git-dir checkout or of a submodule has none, so it is null.
    /// </summary>
    private static string? MainCheckout(string top, string gitDir, string common)
    {
        var commonReal = RealPath.Of(common) ?? common;
        if (string.Equals(RealPath.Of(gitDir) ?? gitDir, commonReal, StringComparison.Ordinal))
        {
            return top;
        }

        var candidate = Path.GetDirectoryName(common.TrimEnd('/'));
        return candidate is not null && string.Equals(RealPath.Of(Path.Combine(candidate, ".git")) ?? string.Empty, commonReal, StringComparison.Ordinal)
            ? RealPath.Of(candidate) ?? candidate
            : null;
    }

    private static Task<string?> CommonDir(string directory, CancellationToken cancellationToken) => Git(directory, ["--git-common-dir"], cancellationToken);

    private static Task<string?> Git(string directory, string[] queries, CancellationToken cancellationToken) =>
        Run(directory, ["rev-parse", "--path-format=absolute", .. queries], cancellationToken);

    private static async Task<string?> Run(string directory, string[] args, CancellationToken cancellationToken)
    {
        var start = ChildEnvironment.Start("git", ["-C", directory, .. args]);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process? git;
        try
        {
            git = Process.Start(start);
        }
        catch (Win32Exception)
        {
            return null;   // no git on PATH
        }

        using (git)
        {
            return git is null ? null : await Answer(git, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<string?> Answer(Process git, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_budget);
        try
        {
            var output = git.StandardOutput.ReadToEndAsync(deadline.Token);
            var error = git.StandardError.ReadToEndAsync(deadline.Token);
            await git.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            var text = (await output.ConfigureAwait(false)).Trim();
            _ = await error.ConfigureAwait(false);   // 'not a git repository' and the like: no repo
            return git.ExitCode == 0 && text.Length > 0 ? text : null;
        }
        catch (OperationCanceledException)
        {
            git.Kill();   // the budget or the caller's own cancellation: never leave git running
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return null;
        }
    }
}

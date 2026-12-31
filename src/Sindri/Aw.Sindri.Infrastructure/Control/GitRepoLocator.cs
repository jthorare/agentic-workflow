using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// Repo resolution through git (API spec §3.1). A checkout's own top level is matched against the entries' real paths; a linked worktree is matched through the git folder it shares with its main
/// checkout, once that folder points back at it (<see cref="GitCheckout"/>). A clove clone is matched by its place, below '&lt;repo&gt;.clove'. A '.git' file or an origin remote URL alone never names
/// a repo, because anyone can write one in a scratch directory. Outside git, without git, or when a git call doesn't answer within 5 s, there is no repo.
/// </summary>
internal sealed class GitRepoLocator : IRepoLocator
{
    private const string ClovesSuffix = ".clove";
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);

    public async ValueTask<RepoName?> Locate(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (repos.Count == 0 || await Checkout(directory, cancellationToken).ConfigureAwait(false) is not { } checkout)
        {
            return null;
        }

        var real = RealEntries(repos);
        if ((Owner(checkout, real) ?? RepoScope.Longest(checkout.Home, real)) is { } found)
        {
            return found;
        }

        // a submodule of a linked worktree: its repository is the one of the worktree around it
        return !checkout.IsGitFolder && await Run(directory, ["rev-parse", "--show-superproject-working-tree"], cancellationToken).ConfigureAwait(false) is { } around
            ? await Locate(around, repos, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async ValueTask<RepoPlacement?> Place(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (await Checkout(directory, cancellationToken).ConfigureAwait(false) is not { Top: { } top } checkout)
        {
            return null;
        }

        var real = RealEntries(repos);
        return new RepoPlacement(top, Named(real, r => Same(r.Path, top)) ?? Owner(checkout, real));
    }

    public string Real(string path) => RealPath.Of(path) ?? path;

    // The entry this checkout is a checkout of, never one that only contains it: a clone nested in a profiled repo has no owner.
    private static RepoName? Owner(GitCheckout checkout, List<RepoEntry> real) =>
        Named(real, r => Same(r.Path, checkout.Home) || (checkout.IsGitFolder && GitCheckout.GitFolderOf(r.Path) is { } git && Same(git, checkout.Home)))
        ?? RepoScope.Longest(checkout.Home, [.. real.Select(static r => r with { Path = GitCheckout.Real(r.Path + ClovesSuffix) })]);

    private static RepoName? Named(List<RepoEntry> real, Func<RepoEntry, bool> matches) =>
        real.Where(r => matches(r) && RepoName.TryFrom(r.Name, out _)).Select(static r => (RepoName?)RepoName.From(r.Name)).FirstOrDefault();

    private static List<RepoEntry> RealEntries(IReadOnlyList<RepoEntry> repos) => [.. repos.Select(static r => r with { Path = Path.TrimEndingDirectorySeparator(RealPath.Of(r.Path) ?? r.Path) })];   // a link loop: kept as written

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

    private static async Task<GitCheckout?> Checkout(string directory, CancellationToken cancellationToken)
    {
        if (await Git(directory, ["--git-dir", "--git-common-dir"], cancellationToken).ConfigureAwait(false) is not { } answer || answer.Split('\n') is not [var gitDir, var common])
        {
            return null;
        }

        var top = await Git(directory, ["--show-toplevel"], cancellationToken).ConfigureAwait(false);   // null in a bare repo and inside a git folder
        return GitCheckout.From(directory, gitDir, common, top);
    }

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

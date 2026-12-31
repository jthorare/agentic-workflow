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

        return await Around(directory, checkout, cancellationToken).ConfigureAwait(false) is { } around ? await Locate(around, repos, cancellationToken).ConfigureAwait(false) : null;
    }

    public async ValueTask<RepoPlacement?> Place(string directory, IReadOnlyList<RepoEntry> repos, CancellationToken cancellationToken)
    {
        if (await Checkout(directory, cancellationToken).ConfigureAwait(false) is not { Top: { } top } checkout)
        {
            return null;
        }

        var real = RealEntries(repos);
        if ((Named(real, r => Same(r.Path, top)) ?? Owner(checkout, real)) is { } name)
        {
            return new RepoPlacement(top, name);
        }

        var around = await Around(directory, checkout, cancellationToken).ConfigureAwait(false);
        return new RepoPlacement(top, around is null ? null : (await Place(around, repos, cancellationToken).ConfigureAwait(false))?.Repo);
    }

    public string Real(string path) => RealPath.Of(path) ?? path;

    // The entry this checkout is a checkout of, never one that only contains it: a clone nested in a profiled repo has no owner.
    private static RepoName? Owner(GitCheckout checkout, List<RepoEntry> real) =>
        Named(real, r => Same(r.Path, checkout.Home) || checkout.SharesGitFolderOf(r.Path))
        ?? RepoScope.Longest(checkout.Home, [.. real.Select(static r => r with { Path = RealPath.Normal(r.Path + ClovesSuffix) })]);

    private static RepoName? Named(List<RepoEntry> real, Func<RepoEntry, bool> matches) =>
        real.Where(r => matches(r) && RepoName.TryFrom(r.Name, out _)).Select(static r => (RepoName?)RepoName.From(r.Name)).FirstOrDefault();

    private static List<RepoEntry> RealEntries(IReadOnlyList<RepoEntry> repos) => [.. repos.Select(static r => r with { Path = RealPath.Normal(r.Path) })];

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

    // The checkout a submodule sits in, as the files around it say, or null when this is no submodule.
    private static async Task<string?> Around(string directory, GitCheckout checkout, CancellationToken cancellationToken) =>
        checkout is { Top: not null, IsGitFolder: false } ? await Git(directory, ["--show-superproject-working-tree"], cancellationToken).ConfigureAwait(false) : null;

    // One call answers all three. The top level goes last: git names none in a bare repo or inside a git folder, and fails there after it has printed the other two.
    private static async Task<GitCheckout?> Checkout(string directory, CancellationToken cancellationToken) =>
        await Git(directory, ["--git-dir", "--git-common-dir", "--show-toplevel"], cancellationToken).ConfigureAwait(false) is { } answer
        && answer.Split('\n') is [var gitDir, var common, .. var top] && top.Length <= 1
            ? GitCheckout.From(directory, gitDir, common, top.FirstOrDefault())
            : null;

    private static Task<string?> Git(string directory, string[] queries, CancellationToken cancellationToken) =>
        Run(ChildEnvironment.Start("git", ["-C", directory, "rev-parse", "--path-format=absolute", .. queries]), cancellationToken);

    private static async Task<string?> Run(ProcessStartInfo start, CancellationToken cancellationToken)
    {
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
            return text.Length > 0 ? text : null;   // a failed rev-parse still printed what it knew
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

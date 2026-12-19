using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Control;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// The git adapter against a real temp repository with a linked worktree (git worktree add) beside the main checkout, not
/// inside it, so no path-prefix or show-toplevel shortcut can pass. The temp directory is named through its unresolved
/// path (on macOS /var is a link to /private/var), so the match runs on real paths.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class GitRepoLocatorContractTests : RepoLocatorContract, IDisposable
{
    private readonly TempHome _temp = new();

    public void Dispose() => _temp.Dispose();

    protected override IRepoLocator Create() => new GitRepoLocator();

    protected override async ValueTask<(string MainCheckout, string InWorktree)> RepoWithWorktree()
    {
        var main = Path.Combine(_temp.Path, "main");
        var worktree = Path.Combine(_temp.Path, "wt-x");   // outside the main checkout: only the common dir can name 'main'
        _ = Directory.CreateDirectory(main);
        await Git(main, IsolatedGit.Init());
        await Git(main, [.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "init"]);
        await Git(main, "worktree", "add", "-q", worktree);
        var inside = Path.Combine(worktree, "src");
        _ = Directory.CreateDirectory(inside);
        return (main, inside);
    }

    protected override ValueTask<string> OutsideGit()
    {
        var outside = Path.Combine(_temp.Path, "outside");
        _ = Directory.CreateDirectory(outside);
        return ValueTask.FromResult(outside);
    }

    [Fact]
    public async Task A_worktree_of_a_bare_repo_resolves_to_the_profiled_bare_path()
    {
        var bare = Path.Combine(_temp.Path, "bare.git");
        var seed = Path.Combine(_temp.Path, "seed");
        _ = Directory.CreateDirectory(seed);
        await Git(seed, IsolatedGit.Init());
        await Git(seed, [.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "init"]);
        await Git(_temp.Path, "clone", "-q", "--bare", seed, bare);
        var worktree = Path.Combine(_temp.Path, "bare-wt");
        await Git(bare, "worktree", "add", "-q", "--detach", worktree);

        var repo = await new GitRepoLocator().Locate(worktree, [new RepoEntry("barerepo", bare)], TestContext.Current.CancellationToken);

        Assert.Equal(RepoName.From("barerepo"), repo);
    }

    [Fact]
    public async Task A_standalone_clone_resolves_through_a_unique_matching_origin()
    {
        var main = await RepoWithOrigin("main", "git@github.com:Acme/api.git");
        var clone = await RepoWithOrigin("cow-clone", "https://github.com/acme/api");
        var other = await RepoWithOrigin("other", "https://github.com/acme/web.git");
        var locator = new GitRepoLocator();
        var repos = new[] { new RepoEntry("api", main), new RepoEntry("web", other) };

        var located = await locator.Locate(clone, repos, TestContext.Current.CancellationToken);
        var placed = await locator.Place(clone, repos, TestContext.Current.CancellationToken);

        Assert.Equal(RepoName.From("api"), located);
        Assert.Equal(RepoName.From("api"), placed?.Repo);
    }

    [Fact]
    public async Task A_standalone_clone_with_an_ambiguous_origin_has_no_repo()
    {
        var one = await RepoWithOrigin("one", "https://github.com/acme/api.git");
        var two = await RepoWithOrigin("two", "git@github.com:acme/api.git");
        var clone = await RepoWithOrigin("clone", "https://github.com/acme/api");

        var located = await new GitRepoLocator().Locate(clone, [new RepoEntry("first", one), new RepoEntry("second", two)], TestContext.Current.CancellationToken);

        Assert.Null(located);
    }

    private async Task<string> RepoWithOrigin(string name, string remote)
    {
        var path = Path.Combine(_temp.Path, name);
        _ = Directory.CreateDirectory(path);
        await Git(path, IsolatedGit.Init());
        await Git(path, "remote", "add", "origin", remote);
        return path;
    }

    private static async Task Git(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git", ["-C", directory, .. args]) { UseShellExecute = false, RedirectStandardError = true };
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        using var git = Process.Start(start)!;   // why: Start returns a process for a command it found
        var error = await git.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await git.WaitForExitAsync(TestContext.Current.CancellationToken);
        Assert.True(git.ExitCode == 0, $"git {string.Join(' ', args)}: {error}");
    }
}

using Aw.Sindri.Client.Adapters;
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
    public async Task A_directory_with_a_spoofed_origin_url_gets_no_repo()
    {
        var main = await RepoWithOrigin("main", "git@github.com:Acme/api.git");
        var spoof = await RepoWithOrigin("scratch", "https://github.com/acme/api");
        var locator = new GitRepoLocator();
        var repos = new[] { new RepoEntry("api", main) };

        Assert.Null(await locator.Locate(spoof, repos, TestContext.Current.CancellationToken));
        Assert.Null((await locator.Place(spoof, repos, TestContext.Current.CancellationToken))?.Repo);
    }

    [Fact]
    public async Task A_hand_written_git_file_gets_no_repo()
    {
        var (main, inWorktree) = await RepoWithWorktree();
        var repos = new[] { new RepoEntry("demo", main) };

        await NoRepo(Scratch("to-main", Path.Combine(main, ".git")), repos);
        await NoRepo(Scratch("to-worktree", Path.Combine(main, ".git", "worktrees", "wt-x")), repos);

        // a link to the worktree's own .git file, which git wrote and which points back at the worktree
        var linked = Directory.CreateDirectory(Path.Combine(_temp.Path, "linked")).FullName;
        _ = File.CreateSymbolicLink(Path.Combine(linked, ".git"), Path.Combine(Path.GetDirectoryName(inWorktree)!, ".git"));   // why: the directory is below the worktree
        await NoRepo(linked, repos);
    }

    [Fact]
    public async Task A_git_folder_that_claims_a_profiled_repo_gets_no_repo()
    {
        var (main, _) = await RepoWithWorktree();
        var repos = new[] { new RepoEntry("demo", main) };

        var worktree = await RepoWithOrigin("claims-worktree", "https://github.com/acme/api");
        await Git(worktree, "config", "core.worktree", main);
        Assert.Null(await new GitRepoLocator().Locate(worktree, repos, TestContext.Current.CancellationToken));

        var common = await RepoWithOrigin("claims-common", "https://github.com/acme/api");
        await File.WriteAllTextAsync(Path.Combine(common, ".git", "commondir"), Path.Combine(main, ".git"), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(common, ".git", "gitdir"), Path.Combine(common, ".git"), TestContext.Current.CancellationToken);
        await NoRepo(common, repos);
    }

    [Fact]
    public async Task A_clone_inside_a_profiled_repo_is_located_in_it_but_not_placed_on_it()
    {
        var (main, _) = await RepoWithWorktree();
        var nested = await RepoWithOrigin("main/vendor", "https://github.com/acme/vendor");
        var repos = new[] { new RepoEntry("demo", main) };

        Assert.Equal(RepoName.From("demo"), await new GitRepoLocator().Locate(nested, repos, TestContext.Current.CancellationToken));
        Assert.Null((await new GitRepoLocator().Place(nested, repos, TestContext.Current.CancellationToken))?.Repo);
    }

    [Fact]
    public async Task A_worktree_with_a_relative_back_pointer_or_reached_through_a_link_resolves()
    {
        var (main, inWorktree) = await RepoWithWorktree();
        var pointer = Path.Combine(main, ".git", "worktrees", "wt-x", "gitdir");
        await File.WriteAllTextAsync(pointer, "../../../../wt-x/.git\n", TestContext.Current.CancellationToken);   // what 'git worktree add --relative-paths' writes
        var link = Path.Combine(_temp.Path, "link");
        _ = Directory.CreateSymbolicLink(link, inWorktree);

        await IsRepo(inWorktree, [new RepoEntry("demo", main)]);
        await IsRepo(link, [new RepoEntry("demo", main)]);
    }

    [Fact]
    public async Task A_checkout_with_a_separate_git_folder_and_its_worktree_resolve()
    {
        var main = Path.Combine(_temp.Path, "sep");
        await Git(_temp.Path, [.. IsolatedGit.Init(), "--separate-git-dir", Path.Combine(_temp.Path, "sep-store"), main]);
        await Commit(main);
        var worktree = Path.Combine(_temp.Path, "sep-wt");
        await Git(main, "worktree", "add", "-q", worktree);

        await IsRepo(main, [new RepoEntry("demo", main)]);
        await IsRepo(worktree, [new RepoEntry("demo", main)]);
    }

    [Fact]
    public async Task A_submodule_and_its_worktrees_belong_to_the_repo_around_them()
    {
        var (main, inWorktree) = await RepoWithWorktree();
        var library = await RepoWithOrigin("library", "https://github.com/acme/library");
        await Commit(library);
        var linked = Path.GetDirectoryName(inWorktree)!;   // why: the directory is below the worktree
        string[] add = [.. IsolatedGit.NoHooks, "-c", "protocol.file.allow=always", "submodule", "--quiet", "add", library, "sub"];
        await Git(main, add);
        await Git(linked, add);
        var ofSubmodule = Path.Combine(_temp.Path, "sub-wt");
        await Git(Path.Combine(main, "sub"), "worktree", "add", "-q", "--detach", ofSubmodule);

        RepoEntry[] repos = [new RepoEntry("demo", main)];
        await IsRepo(Path.Combine(main, "sub"), repos);
        await IsRepo(Path.Combine(linked, "sub"), repos);
        await IsRepo(ofSubmodule, repos);

        var ofLinkedSubmodule = Path.Combine(_temp.Path, "linked-sub-wt");
        await Git(Path.Combine(linked, "sub"), "worktree", "add", "-q", "--detach", ofLinkedSubmodule);
        await IsRepo(ofLinkedSubmodule, repos);

        // a submodule with an entry of its own, in either order
        var (around, own) = (new RepoEntry("outer", main), new RepoEntry("demo", Path.Combine(main, "sub")));
        await IsRepo(ofSubmodule, [around, own]);
        await IsRepo(ofSubmodule, [own, around]);
    }

    [Fact]
    public async Task An_entry_that_is_itself_a_worktree_of_a_bare_repo_is_located_and_placed()
    {
        var (seed, _) = await RepoWithWorktree();
        var bare = Path.Combine(_temp.Path, "proj", ".bare");
        await Git(_temp.Path, "clone", "-q", "--bare", seed, bare);
        var entry = Path.Combine(_temp.Path, "proj", "trunk");
        await Git(bare, "worktree", "add", "-q", "--detach", entry);
        var inside = Directory.CreateDirectory(Path.Combine(entry, "src")).FullName;

        await IsRepo(inside, [new RepoEntry("demo", entry)]);
    }

    [Fact]
    public async Task A_folder_with_a_git_file_that_names_a_bare_repo_inside_it_is_located_and_so_is_its_worktree()
    {
        var (seed, _) = await RepoWithWorktree();
        var top = Directory.CreateDirectory(Path.Combine(_temp.Path, "layout")).FullName;
        await Git(_temp.Path, "clone", "-q", "--bare", seed, Path.Combine(top, ".bare"));
        await File.WriteAllTextAsync(Path.Combine(top, ".git"), "gitdir: ./.bare\n", TestContext.Current.CancellationToken);
        var notes = Directory.CreateDirectory(Path.Combine(top, "notes")).FullName;
        var worktree = Path.Combine(_temp.Path, "layout-wt");
        await Git(top, "worktree", "add", "-q", "--detach", worktree);
        RepoEntry[] repos = [new RepoEntry("demo", top)];

        Assert.Equal(RepoName.From("demo"), await new GitRepoLocator().Locate(top, repos, TestContext.Current.CancellationToken));
        Assert.Equal(RepoName.From("demo"), await new GitRepoLocator().Locate(notes, repos, TestContext.Current.CancellationToken));
        await IsRepo(worktree, repos);
        await NoRepo(Scratch("to-bare", Path.Combine(top, ".bare")), repos);
    }

    [Fact]
    public async Task A_directory_inside_the_git_folder_is_located_in_its_repo()
    {
        var (main, _) = await RepoWithWorktree();

        var repo = await new GitRepoLocator().Locate(Path.Combine(main, ".git", "refs"), [new RepoEntry("demo", main)], TestContext.Current.CancellationToken);

        Assert.Equal(RepoName.From("demo"), repo);
    }

    [Fact]
    public async Task A_clove_clone_resolves_to_the_repo_it_sits_beside_and_only_to_that_one()
    {
        var (main, _) = await RepoWithWorktree();
        var clone = await RepoWithOrigin("main.clove/fix-login", "https://github.com/acme/api");
        var parent = new RepoEntry("outer", _temp.Path);

        await IsRepo(clone, [parent, new RepoEntry("demo", main)]);
        await NoRepo(clone, [new RepoEntry("other", main + "-other")]);
    }

    private static async Task IsRepo(string directory, RepoEntry[] repos)
    {
        var locator = new GitRepoLocator();
        Assert.Equal(RepoName.From("demo"), await locator.Locate(directory, repos, TestContext.Current.CancellationToken));
        Assert.Equal(RepoName.From("demo"), (await locator.Place(directory, repos, TestContext.Current.CancellationToken))?.Repo);
    }

    private static async Task NoRepo(string directory, RepoEntry[] repos)
    {
        var locator = new GitRepoLocator();
        Assert.Null(await locator.Locate(directory, repos, TestContext.Current.CancellationToken));
        Assert.Null((await locator.Place(directory, repos, TestContext.Current.CancellationToken))?.Repo);
    }

    private string Scratch(string name, string gitDir)
    {
        var path = Directory.CreateDirectory(Path.Combine(_temp.Path, name)).FullName;
        File.WriteAllText(Path.Combine(path, ".git"), $"gitdir: {gitDir}\n");
        return path;
    }

    private static Task Commit(string directory) =>
        Git(directory, [.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "init"]);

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

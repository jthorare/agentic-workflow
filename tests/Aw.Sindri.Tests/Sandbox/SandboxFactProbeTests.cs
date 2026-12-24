using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Sandbox;

/// <summary>The host-side probe of a launch's worktree: a standalone clone, the trusted root it sits under (by real path, never through a symlink) and the gitdir name of a linked worktree.</summary>
[Lane(TestLane.Integration)]
public sealed class SandboxFactProbeTests : IDisposable
{
    private readonly TempHome _temp = new();
    private readonly string _repo;
    private readonly string _git;

    public SandboxFactProbeTests()
    {
        _repo = Path.Combine(_temp.RealPath, "web");
        _git = Path.Combine(_repo, ".git");
        _ = Directory.CreateDirectory(Path.Combine(_git, "worktrees"));
    }

    public void Dispose() => _temp.Dispose();

    private string Dir(params string[] parts)
    {
        var path = Path.Combine([_temp.RealPath, .. parts]);
        _ = Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void A_standalone_clone_under_the_clove_root_is_verified()
    {
        var clone = Dir("web.clove", "feat-x");
        _ = Directory.CreateDirectory(Path.Combine(clone, ".git"));

        var facts = SandboxFactProbe.Probe(_repo, _git, clone, worktreeRoot: null);

        Assert.True(facts.IsStandaloneClone);
        Assert.Equal(Path.Combine(_temp.RealPath, "web.clove"), facts.VerifiedExternalRoot);
        Assert.Null(facts.GitdirName);
    }

    [Fact]
    public void A_linked_worktree_under_the_worktree_root_names_its_gitdir()
    {
        var root = Dir("aw-wt", "web");
        var worktree = Dir("aw-wt", "web", "feature");
        _ = Directory.CreateDirectory(Path.Combine(_git, "worktrees", "feature1"));
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {Path.Combine(_git, "worktrees", "feature1")}\n");

        var facts = SandboxFactProbe.Probe(_repo, _git, worktree, root);

        Assert.False(facts.IsStandaloneClone);
        Assert.Equal(root, facts.VerifiedExternalRoot);
        Assert.Equal("feature1", facts.GitdirName);
    }

    [Fact]
    public void A_gitdir_line_that_points_outside_the_repos_worktrees_names_nothing()
    {
        var worktree = Dir("aw-wt", "web", "feature");
        File.WriteAllText(Path.Combine(worktree, ".git"), $"gitdir: {Dir("elsewhere", "feature")}\n");

        Assert.Null(SandboxFactProbe.Probe(_repo, _git, worktree, Dir("aw-wt", "web")).GitdirName);
    }

    [Fact]
    public void A_worktree_outside_both_roots_is_not_verified()
    {
        var worktree = Dir("tmp", "feature");

        Assert.Null(SandboxFactProbe.Probe(_repo, _git, worktree, Dir("aw-wt", "web")).VerifiedExternalRoot);
    }

    [Fact]
    public void A_worktree_reached_through_a_symlink_is_not_verified()
    {
        var real = Dir("web.clove", "feat-x");
        var link = Path.Combine(Dir("links"), "feat-x");
        _ = Directory.CreateSymbolicLink(link, real);

        Assert.Null(SandboxFactProbe.Probe(_repo, _git, link, worktreeRoot: null).VerifiedExternalRoot);
    }

    [Fact]
    public void A_root_that_is_a_symlink_is_compared_by_its_real_path()
    {
        var real = Dir("disk", "aw-wt-web");
        var worktree = Dir("disk", "aw-wt-web", "feature");
        var link = Path.Combine(Dir("aw-wt"), "web");
        _ = Directory.CreateSymbolicLink(link, real);

        Assert.Equal(real, SandboxFactProbe.Probe(_repo, _git, worktree, link).VerifiedExternalRoot);
    }

    [Fact]
    public void No_worktree_has_no_facts() => Assert.Equal(WorktreeFacts.None, SandboxFactProbe.Probe(_repo, _git, worktree: null, worktreeRoot: null));
}

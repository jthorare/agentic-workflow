using Aw.Sindri.Core;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>
/// A worktree outside the repo (boards spec PR 2): the plan trusts it only under the root the host verified ('&lt;repo&gt;.clove' or the repo's worktree root), binds a standalone clone's
/// '.git' read-only over the read-write clone, names a linked worktree's git state by its gitdir line, and proves the clone's metadata with the 'git-meta-ro' canary.
/// </summary>
public sealed class CloveAndWorktreeSandboxTests
{
    private const string CloveRoot = "/work/web.clove";
    private const string Clone = CloveRoot + "/feat-x";
    private const string AwRoot = "/home/owner/repos/aw-wt/web";

    private static SandboxRequest At(string worktree, WorktreeFacts facts) =>
        Req.WriteScope with { Paths = Req.WriteScope.Paths with { Worktree = worktree, Facts = facts }, Policy = Req.WriteScope.Policy! with { WritablePath = worktree } };

    private static PlanMount? Last(SandboxPlan plan, string path) => plan.Mounts.LastOrDefault(m => string.Equals(m.Path, path, StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public void A_clone_under_the_verified_clove_root_is_planned()
    {
        var plan = SandboxPlannerTests.Build(At(Clone, new WorktreeFacts(VerifiedExternalRoot: CloveRoot)));

        Assert.Equal(PlanMountKind.ReadWrite, Last(plan, Clone)!.Kind);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_worktree_under_the_verified_worktree_root_is_planned()
    {
        var worktree = AwRoot + "/boards-clove";

        var plan = SandboxPlannerTests.Build(At(worktree, new WorktreeFacts(VerifiedExternalRoot: AwRoot, GitdirName: "boards-clove")));

        Assert.Equal(PlanMountKind.ReadWrite, Last(plan, worktree)!.Kind);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/tmp/elsewhere/feat-x", null)]
    [InlineData("/tmp/elsewhere/feat-x", "/home/owner/repos/aw-wt/web")]
    [InlineData("/home/owner/repos/aw-wt/web", "/home/owner/repos/aw-wt/web")]
    [InlineData("/anything", "/")]
    [InlineData("/work/web.clove/../etc/x", "/work/web.clove")]
    public void A_worktree_outside_every_verified_root_is_SND_LAUNCH_015(string worktree, string? root)
    {
        var result = SandboxPlanner.Build(SandboxMechanism.PassThrough, At(worktree, new WorktreeFacts(VerifiedExternalRoot: root)));

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, result.Error.Code);
        Assert.Equal(SandboxReasons.WorktreeOutsideRepo, SandboxRefusal.ReasonOf(result.Error));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_standalone_clone_binds_its_git_read_only_after_the_read_write_clone()
    {
        var plan = SandboxPlannerTests.Build(At(Clone, new WorktreeFacts(IsStandaloneClone: true, VerifiedExternalRoot: CloveRoot)));
        var mounts = plan.Mounts.ToList();

        var clone = mounts.FindLastIndex(m => string.Equals(m.Path, Clone, StringComparison.Ordinal) && m.Kind == PlanMountKind.ReadWrite);
        var git = mounts.FindLastIndex(m => string.Equals(m.Path, Clone + "/.git", StringComparison.Ordinal) && m.Kind == PlanMountKind.ReadOnly);
        Assert.True(clone >= 0 && git > clone, "the .git overlay goes after the clone, so it wins");
        Assert.False(git < mounts.Count - 1 && mounts.Skip(git + 1).Any(m => m.Path.StartsWith(Clone + "/.git", StringComparison.Ordinal) && m.Kind != PlanMountKind.Deny), "nothing reopens .git after its overlay");
        Assert.DoesNotContain(mounts, m => m.Kind == PlanMountKind.ReadWrite && m.Path.StartsWith("/work/web/.git/", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_linked_worktree_binds_the_git_state_its_gitdir_line_names()
    {
        var worktree = AwRoot + "/feature";

        var plan = SandboxPlannerTests.Build(At(worktree, new WorktreeFacts(VerifiedExternalRoot: AwRoot, GitdirName: "feature1")));

        Assert.Equal(PlanMountKind.ReadWrite, Last(plan, "/work/web/.git/worktrees/feature1")!.Kind);
        Assert.Null(Last(plan, "/work/web/.git/worktrees/feature"));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("")]
    public void A_gitdir_name_that_is_not_one_folder_is_SND_LAUNCH_015(string name)
    {
        var result = SandboxPlanner.Build(SandboxMechanism.PassThrough, At(Req.Worktree, new WorktreeFacts(GitdirName: name)));

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, result.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Seatbelt_denies_renaming_a_standalone_clones_git()
    {
        var plan = SandboxPlannerTests.Build(At(Clone, new WorktreeFacts(IsStandaloneClone: true, VerifiedExternalRoot: CloveRoot)));

        var profile = SeatbeltProfile.Render(plan, Req.RunArea, canonical: null);

        Assert.Contains($"(deny file-write* (subpath \"{Clone}/.git\"))", profile, StringComparison.Ordinal);
        Assert.Contains($"(deny file-write-unlink (literal \"{Clone}/.git\"))", profile, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_standalone_clone_runs_git_meta_ro_instead_of_git_ref()
    {
        var plan = SandboxPlannerTests.Build(At(Clone, new WorktreeFacts(IsStandaloneClone: true, VerifiedExternalRoot: CloveRoot)));

        var canaries = SandboxCanaries.For(plan);

        Assert.DoesNotContain(canaries, c => c.Reason == SandboxReasons.GitRef);
        var script = canaries.Single(c => c.Reason == SandboxReasons.GitMetaRo).Script;
        Assert.Contains("mv .git .git.bak", script, StringComparison.Ordinal);
        Assert.Contains(".git/.sindri-canary", script, StringComparison.Ordinal);
        Assert.Contains("git update-ref", script, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_plain_git_worktree_keeps_git_ref()
    {
        var canaries = SandboxCanaries.For(SandboxPlannerTests.Build(Req.WriteScope));

        Assert.Contains(canaries, c => c.Reason == SandboxReasons.GitRef);
        Assert.DoesNotContain(canaries, c => c.Reason == SandboxReasons.GitMetaRo);
    }
}

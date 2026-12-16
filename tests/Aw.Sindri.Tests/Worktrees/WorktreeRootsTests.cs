using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The host-side worktree root, the same order as skills/_shared/worktree-path.sh: $AW_WORKTREE_ROOT, the profile's root per repo, then ~/repos/aw-wt/&lt;repo&gt;; never inside the repo.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeRootsTests
{
    private const string Repo = "/work/web";
    private const string Home = "/home/owner";

    [Fact]
    public void The_environment_root_is_used_as_it_is() =>
        Assert.Equal("/srv/wt/web-dec", WorktreeRoots.Resolve(Repo, "/srv/wt/web-dec", "/ignored", Home).Value);

    [Fact]
    public void The_profile_root_holds_one_folder_per_repo() =>
        Assert.Equal("/home/owner/wt/web", WorktreeRoots.Resolve(Repo, environmentRoot: null, "~/wt", Home).Value);

    [Fact]
    public void With_neither_it_is_the_toolkit_default() =>
        Assert.Equal("/home/owner/repos/aw-wt/web", WorktreeRoots.Resolve(Repo, environmentRoot: null, profileRoot: null, Home).Value);

    [Fact]
    public void A_relative_environment_root_is_read_from_the_main_checkout() =>
        Assert.Equal("/work/wt", WorktreeRoots.Resolve(Repo, "../wt", profileRoot: null, Home).Value);

    [Theory]
    [InlineData("/work/web")]
    [InlineData("/work/web/.claude/worktrees")]
    [InlineData("wt")]
    public void A_root_inside_the_repo_is_SND_WT_001(string root)
    {
        var resolved = WorktreeRoots.Resolve(Repo, root, profileRoot: null, Home);

        Assert.True(resolved.IsError);
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, resolved.Error.Code);
    }
}

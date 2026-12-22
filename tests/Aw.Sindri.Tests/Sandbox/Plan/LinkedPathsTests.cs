using Aw.Sindri.Core;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>The denies the builder adds for a closed path that is a link: where they go, when there are none, and when the plan is refused.</summary>
public sealed class LinkedPathsTests
{
    private const string Disk = "/disk/aw";

    // The host's links, each a folder and where it leads; a path below a link is below its target.
    private static SandboxHostFacts Host(params (string Link, string? Target)[] links) => Req.Host with
    {
        RealPath = path =>
        {
            foreach (var (link, target) in links)
            {
                if (LinkedPaths.Within(path, link))
                {
                    return target is null ? null : target + path[link.Length..];
                }
            }

            return path;
        },
    };

    private static bool Is(PlanMount mount, PlanMountKind kind, string path) => mount.Kind == kind && string.Equals(mount.Path, path, StringComparison.Ordinal);

    private static SandboxPlan Build(SandboxHostFacts host) => SandboxPlannerTests.Build(Req.WriteScope with { Host = host });

    [Fact, Trait("Lane", "unit")]
    public void Without_a_link_the_plan_is_the_same_mount_for_mount_and_keeps_its_hash()
    {
        var before = SandboxPlannerTests.Build(Req.WriteScope);

        var after = Build(Host());

        Assert.Equal(before.Mounts, after.Mounts);
        Assert.Equal(before.PlanHash, after.PlanHash);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_real_folder_is_denied_once_before_anything_is_bound_into_the_home()
    {
        var plan = Build(Host((Req.SindriHome, Disk)));

        var deny = Assert.Single(plan.Mounts, static m => m.Path.StartsWith("/disk", StringComparison.Ordinal));
        Assert.Equal((Disk, PlanMountKind.Deny), (deny.Path, deny.Kind));
        Assert.Contains(Req.SindriHome, deny.Reason, StringComparison.Ordinal);
        var mounts = plan.Mounts.ToList();
        Assert.True(mounts.IndexOf(deny) < mounts.FindIndex(static m => m.Path == Req.SindriHome + "/launches"));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_login_folder_that_is_a_link_is_denied_at_its_real_path()
    {
        var plan = Build(Host((Req.Home + "/.ssh", "/disk/ssh")));

        Assert.Contains(plan.Mounts, static m => Is(m, PlanMountKind.Deny, "/disk/ssh"));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_toolkit_link_in_the_state_directory_is_not_followed()
    {
        var host = Host((Req.StateDir + "/toolkit", "/srv/toolkit"), (Req.StateDir + "/packets", "/srv/packets")) with
        {
            DirectoryEntries = static folder => folder == Req.StateDir ? ["packets", "toolkit"] : [],
        };

        var plan = Build(host);

        Assert.Contains(plan.Mounts, static m => Is(m, PlanMountKind.Deny, "/srv/packets"));
        Assert.DoesNotContain(plan.Mounts, static m => m.Path == "/srv/toolkit");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_toolkit_below_a_closed_real_folder_is_shown_read_only_above_the_deny()
    {
        var mounts = Build(Host((Req.StateDir + "/toolkit", "/disk/repos/toolkit"), (Req.SindriHome, "/disk"))).Mounts.ToList();

        var deny = mounts.FindIndex(static m => Is(m, PlanMountKind.Deny, "/disk"));
        Assert.True(deny >= 0 && deny < mounts.FindIndex(static m => Is(m, PlanMountKind.ReadOnly, "/disk/repos/toolkit")));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_home_that_is_the_toolkit_is_refused_and_both_paths_are_named()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, Req.WriteScope with { Host = Host((Req.StateDir + "/toolkit", "/srv/toolkit"), (Req.SindriHome, "/srv/toolkit")) });

        Assert.True(plan.IsError);
        Assert.Contains(Req.SindriHome, plan.Error.Message, StringComparison.Ordinal);
        Assert.Contains("/srv/toolkit", plan.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Req.Home)]
    [InlineData(Req.StateDir)]
    [InlineData(Req.SindriHome)]
    public void A_home_without_a_real_path_is_refused(string home)
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, Req.WriteScope with { Host = Host((home, null)) });

        Assert.True(plan.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, plan.Error.Code);
        Assert.Contains(home, plan.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_worktree_that_is_the_real_folder_is_refused_and_both_paths_are_named()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Bubblewrap, Req.WriteScope with { Host = Host((Req.SindriHome, Req.Worktree)) });

        Assert.True(plan.IsError);
        Assert.Contains(Req.SindriHome, plan.Error.Message, StringComparison.Ordinal);
        Assert.Contains(Req.Worktree, plan.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_worktree_below_the_real_folder_is_bound_above_the_deny()
    {
        var mounts = Build(Host((Req.SindriHome, "/work"))).Mounts.ToList();

        var deny = mounts.FindIndex(static m => Is(m, PlanMountKind.Deny, "/work"));
        Assert.True(deny >= 0 && deny < mounts.FindIndex(static m => Is(m, PlanMountKind.ReadWrite, Req.Worktree)));
    }
}

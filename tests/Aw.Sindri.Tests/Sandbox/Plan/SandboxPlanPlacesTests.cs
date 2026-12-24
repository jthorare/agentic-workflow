using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.Sandbox.Bubblewrap;
using Microsoft.Extensions.Time.Testing;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>An unusual place for Sindri's home, the state folder or the owner's home is refused on Seatbelt.</summary>
public sealed class SandboxPlanPlacesTests
{
    private static SandboxRequest At(string state, string sindriHome, string? home = null) => Req.WriteScope with
    {
        Host = Req.Host with { Home = home ?? Req.Home, StateDir = state, SindriHome = sindriHome, CsBinDir = string.Empty },
        Paths = Req.WriteScope.Paths with { RunArea = sindriHome + "/workflow/areas/run-1", RunDirectory = sindriHome + "/workflow/runs/x/s/1" },
        Login = null,
    };

    private static void AssertRefused(SandboxRequest request)
    {
        foreach (var asked in new[] { request, request with { Policy = new StepPolicy([], StepPermissionMode.ReadOnly, WritablePath: null) } })
        {
            var result = SandboxPlanner.Build(SandboxMechanism.Seatbelt, asked);

            AssertPlaceRefusal(result);
        }
    }

    private static void AssertPlaceRefusal(Result<SandboxPlan> result)
    {
        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.LaunchUnconfinable.Code, result.Error.Code);
        Assert.Equal("unprotected-place", SandboxRefusal.ReasonOf(result.Error));
        Assert.Contains("choose another place for Sindri's home", result.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/logs/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/probe/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/digests/sindri-app")]
    [InlineData("/private/tmp/0a1b/state", "/private/tmp/0a1b/state/sindri-app")]
    [InlineData("/tmp/cafe/state", "/tmp/cafe/state/sindri-app")]
    [InlineData("/TMP/CAFE", "/home/owner/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/Private/tmp/12ab")]
    [InlineData("/System/Volumes/Data/private/tmp/12ab", "/home/owner/sindri-app")]
    [InlineData("/private/tmp/MSBuild123", "/private/tmp/MSBuild123/sindri-app")]
    [InlineData("/work/web/.claude/worktrees/sindri-x-1/state", "/home/owner/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/work/web/.claude/worktrees/sindri-x-1/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/WORK/web/.claude/worktrees/SINDRI-X-1/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/judge/x/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.Agentic-Workflow/Judge/x/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.nuget/packages/x/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/var/folders/ab/cd/T/xcrun_db-x/sindri-app")]
    public void An_unusual_place_is_refused(string state, string sindriHome) => AssertRefused(At(state, sindriHome));

    [Fact, Trait("Lane", "unit")]
    public void An_unusual_place_for_the_owners_home_is_refused() => AssertRefused(At(Req.StateDir, Req.SindriHome, home: "/private/tmp/beef"));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/logs-sindri")]
    [InlineData("/tmp/mw.ab12/state", "/tmp/mw.ab12/state/sindri-app")]
    [InlineData("/private/tmp/aw-0a1b2c3d", "/private/tmp/aw-0a1b2c3d/sindri-app")]
    [InlineData("/var/folders/ab/cd/T/0a1b", "/var/folders/ab/cd/T/0a1b/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/sindri-team")]
    [InlineData("/home/owner/.agentic-workflow", "/srv/sindri")]
    public void A_normal_place_is_planned(string state, string sindriHome)
    {
        var result = SandboxPlanner.Build(SandboxMechanism.Seatbelt, At(state, sindriHome));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_workspace_that_contains_Sindris_home_is_refused()
    {
        var request = At(Req.StateDir, Req.SindriHome);

        AssertPlaceRefusal(SandboxPlanner.Build(SandboxMechanism.Seatbelt, request with
        {
            Paths = request.Paths with { Repo = Req.Home, GitCommonDir = Req.Home + "/.git", Worktree = Req.Home },
            Policy = new StepPolicy([], StepPermissionMode.Default, Req.Home),
        }));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("/private/tmp/0a1b")]
    [InlineData("/work/web/.claude/worktrees/sindri-x-1/w")]
    [InlineData("/home/owner/.nuget/packages/x")]
    [InlineData(null)]
    public void A_run_area_that_leads_to_an_unusual_place_is_refused(string? target)
    {
        var areas = Req.SindriHome + "/workflow/areas";
        string? Real(string path) => !path.StartsWith(areas, StringComparison.Ordinal) ? path : target is null ? null : target + path[areas.Length..];

        AssertPlaceRefusal(SandboxPlanner.Build(SandboxMechanism.Seatbelt, At(Req.StateDir, Req.SindriHome), Real));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("/private/tmp/0a1b2c3d4e5f")]
    [InlineData("/work/web/.claude/worktrees/sindri-x-1/w")]
    public void The_seatbelt_sandbox_follows_a_link_to_the_run_areas(string target)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link");
        var root = Directory.CreateTempSubdirectory("aw-places-").FullName;
        try
        {
            var sindriHome = root + "/sindri";
            _ = Directory.CreateDirectory(sindriHome + "/workflow");
            _ = Directory.CreateSymbolicLink(sindriHome + "/workflow/areas", target);
            var options = new SeatbeltOptions("sandbox-exec", "git", TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(20));
            var sandbox = new SeatbeltSandbox(options, new FakeProcesses(), new LaunchSecretRegistry(), new FakeTimeProvider(), _ => 51234, _ => root + "/short");

            AssertPlaceRefusal(sandbox.Plan(At(root + "/state", sindriHome)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void A_plan_that_names_no_plan_file_is_refused()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Seatbelt, Req.WriteScope).Value;
        var without = plan with { Environment = [.. plan.Environment.Where(e => !string.Equals(e.Name, "AW_SANDBOX_PLAN", StringComparison.Ordinal))] };

        var refused = SeatbeltPlan.Check(without, Req.RunArea, SessionHomePaths.For(Req.SindriHome, Req.WriteScope.Launch), Req.SindriHome + "/launches/" + Req.WriteScope.Launch.Value + "/login");

        Assert.Equal(SindriErrors.LaunchSelfCheckFailed.Code, refused?.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_self_check_tries_to_write_the_agents_files()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Seatbelt, Req.WriteScope).Value;

        var script = SandboxCanaries.For(plan, seatbelt: true).Single(c => c.Reason == SandboxReasons.FsWrite).Script;

        Assert.Contains($"can '{SandboxPaths.SeatbeltAgentFiles(Req.RunArea)}' && fail", script, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_plan_whose_agent_files_folder_is_not_the_protected_one_is_refused()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Seatbelt, Req.WriteScope).Value;
        var other = plan with { Environment = [.. plan.Environment.Select(e => string.Equals(e.Name, "AW_SANDBOX_PLAN", StringComparison.Ordinal) ? e with { Value = "/elsewhere/sandbox-plan.json" } : e)] };

        var refused = SeatbeltPlan.Check(other, Req.RunArea, SessionHomePaths.For(Req.SindriHome, Req.WriteScope.Launch), Req.SindriHome + "/launches/" + Req.WriteScope.Launch.Value + "/login");

        Assert.Equal(SindriErrors.LaunchSelfCheckFailed.Code, refused?.Code);
    }
}

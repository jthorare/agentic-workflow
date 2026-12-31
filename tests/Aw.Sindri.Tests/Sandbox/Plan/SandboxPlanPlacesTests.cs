using Aw.Sindri.Core;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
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

            Assert.True(result.IsError);
            Assert.Equal(SindriErrors.LaunchUnconfinable.Code, result.Error.Code);
            Assert.Contains("choose another place for Sindri's home", result.Error.Message, StringComparison.Ordinal);
        }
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
    public void An_unusual_place_is_refused(string state, string sindriHome) => AssertRefused(At(state, sindriHome));

    [Fact, Trait("Lane", "unit")]
    public void An_unusual_place_for_the_owners_home_is_refused() => AssertRefused(At(Req.StateDir, Req.SindriHome, home: "/private/tmp/beef"));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/sindri-app")]
    [InlineData("/home/owner/.agentic-workflow", "/home/owner/.agentic-workflow/logs-sindri")]
    [InlineData("/tmp/mw.ab12/state", "/tmp/mw.ab12/state/sindri-app")]
    [InlineData("/private/tmp/aw-0a1b2c3d", "/private/tmp/aw-0a1b2c3d/sindri-app")]
    [InlineData("/var/folders/ab/cd/T/0a1b", "/var/folders/ab/cd/T/0a1b/sindri-app")]
    public void A_normal_place_is_planned(string state, string sindriHome)
    {
        var result = SandboxPlanner.Build(SandboxMechanism.Seatbelt, At(state, sindriHome));

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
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

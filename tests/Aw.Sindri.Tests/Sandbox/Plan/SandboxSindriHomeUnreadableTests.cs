using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Workflow.Code;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Plan;

/// <summary>
/// A pair code is minted only for a caller that sends this start's token (remote access, 2026-12-22), so no sandbox Sindri launches may read Sindri's home or
/// the token file: bubblewrap and Seatbelt, every agent, the owner's-copy and the agent's-own-home logins, and the plain processes.
/// </summary>
public sealed class SandboxSindriHomeUnreadableTests
{
    private const string TokenFile = Req.SindriHome + "/auth/human.token";

    public static TheoryData<SandboxMechanism, string> Launches()
    {
        var data = new TheoryData<SandboxMechanism, string>();
        foreach (var mechanism in (SandboxMechanism[])[SandboxMechanism.Bubblewrap, SandboxMechanism.Seatbelt])
        {
            foreach (var agent in (string[])["claude-code", "codex", "cursor", "antigravity"])
            {
                data.Add(mechanism, agent);
            }
        }

        return data;
    }

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Launches))]
    public void No_agent_launch_reads_the_token_file(SandboxMechanism mechanism, string agent)
    {
        var request = Req.WriteScope with { Target = AgentId.From(agent) };
        var copy = SandboxPlanner.Build(mechanism, request);
        Assert.True(copy.IsSuccess, copy.IsError ? copy.Error.Message : string.Empty);
        Hidden(copy.Value);
        Hidden(SandboxPlanner.Build(mechanism, request with { Login = StagedCopy(request) }));

        var own = SandboxPlanner.Build(mechanism, request with { Login = OwnHome(agent) });
        if (own.IsSuccess)
        {
            Hidden(own.Value);   // a refused plan launches nothing
        }
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(SandboxMechanism.Bubblewrap)]
    [InlineData(SandboxMechanism.Seatbelt)]
    public void No_plain_process_reads_the_token_file(SandboxMechanism mechanism)
    {
        var code = CodeRunSandbox.Request(LaunchId.From("LCH-" + new string('e', 32)), "/opt/sindri/sindri-code-runner", Req.RunArea, Req.Repo, Req.Host);

        Hidden(ProcessSandboxPlanner.Build(mechanism, code));
    }

    private static void Hidden(Aw.Kernel.Result<SandboxPlan> plan)
    {
        Assert.True(plan.IsSuccess, plan.IsError ? plan.Error.Message : string.Empty);
        Hidden(plan.Value);
    }

    // why: the last entry that covers a path decides what is there, for a bubblewrap mount stack and for a Seatbelt profile alike; a link is judged on its target
    private static void Hidden(SandboxPlan plan)
    {
        var last = plan.Mounts.Last(m => m.Kind != PlanMountKind.Link && Covers(m.Path, TokenFile));
        Assert.True(last.Kind is PlanMountKind.Deny or PlanMountKind.Tmpfs, $"{last.Kind} at {last.Path} shows the token file");
        Assert.DoesNotContain(plan.Mounts, static m => m.Kind != PlanMountKind.Link && m.Source is { } source && Covers(source, TokenFile));   // and no bind shows it somewhere else
    }

    private static bool Covers(string directory, string path) =>
        string.Equals(path, directory, StringComparison.Ordinal) || path.StartsWith(directory.TrimEnd('/') + "/", StringComparison.Ordinal);

    private static PreparedLogin StagedCopy(SandboxRequest request)
    {
        var staged = $"{Req.SindriHome}/launches/{request.Launch.Value}/login";
        return new(ModelLoginSource.OwnerCopy, [new LoginMount(staged, Req.Home + "/.agent-run", MountMode.ReadWrite)],
            new Dictionary<string, string>(StringComparer.Ordinal), [Req.Home + "/.agent-run"], new LoginHandle(staged));
    }

    private static PreparedLogin OwnHome(string agent)
    {
        var home = Req.SindriHome + "/agent-homes/" + agent;
        return new(ModelLoginSource.SeparateLogin, [new LoginMount(home, home, MountMode.ReadWrite)],
            new Dictionary<string, string>(StringComparer.Ordinal), [home], new LoginHandle("separate-login:" + agent));
    }
}

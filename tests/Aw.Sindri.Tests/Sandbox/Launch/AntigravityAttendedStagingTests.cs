using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Sandbox;
using Aw.Sindri.Tests.Sandbox.Egress;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>Attended Antigravity launches in a sandbox stage turn hooks, MCP config and onboarding into the per-launch login copy.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class AntigravityAttendedStagingTests : IDisposable
{
    private readonly TempDirectory _temp = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task Attended_antigravity_card_open_stages_turn_hooks_in_sandbox_login_dir()
    {
        var (stages, request) = Setup("open", LaunchMode.Open, opening: "You are the agent of board card crd_1.");

        var built = await stages.Request(request, chosenSession: null, Token);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        var loginDir = built.Value.Login!.Handle.Value;
        using var hooksDoc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "hooks.json"), Token));
        var hooks = hooksDoc.RootElement.GetProperty("aw:sindri-turn-hooks");
        Assert.Contains(LaunchFiles.StartedSuffix, hooks.GetProperty("SessionStart")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.Contains(LaunchFiles.TurnEndedSuffix, hooks.GetProperty("Stop")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.True(hooks.TryGetProperty("PreInvocation", out _));
        Assert.True(File.Exists(Path.Combine(loginDir, "config", "mcp_config.json")));
        using var settingsDoc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(loginDir, "antigravity-cli", "settings.json"), Token));
        var trusted = settingsDoc.RootElement.GetProperty("trustedWorkspaces").EnumerateArray().Select(static e => e.GetString()).ToList();
        Assert.Equal([request.Worktree], trusted);
    }

    [Fact]
    public async Task Attended_antigravity_resume_stages_resumed_session_start_and_turn_hooks()
    {
        var (stages, request) = Setup("resume", LaunchMode.Resume, opening: null, resume: SessionId.From("5e55e55e-0000-4000-8000-000000000001"));

        var built = await stages.Request(request, chosenSession: null, Token);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        var loginDir = built.Value.Login!.Handle.Value;
        using var hooksDoc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "hooks.json"), Token));
        var hooks = hooksDoc.RootElement.GetProperty("aw:sindri-turn-hooks");
        var starts = hooks.GetProperty("SessionStart").EnumerateArray().Select(static h => h.GetProperty("command").GetString() ?? string.Empty).ToList();
        Assert.Contains(starts, static c => c.Contains(LaunchFiles.TurnEndedSuffix, StringComparison.Ordinal));
        Assert.Contains(starts, static c => c.Contains(LaunchFiles.StartedSuffix, StringComparison.Ordinal));
        Assert.True(hooks.TryGetProperty("Stop", out _));
    }

    [Fact]
    public async Task Attended_antigravity_plain_open_without_opening_stages_start_hook_only()
    {
        var (stages, request) = Setup("plain", LaunchMode.Open, opening: null);

        var built = await stages.Request(request, chosenSession: null, Token);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        var loginDir = built.Value.Login!.Handle.Value;
        using var hooksDoc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(loginDir, "config", "hooks.json"), Token));
        var hooks = hooksDoc.RootElement.GetProperty("aw:sindri-turn-hooks");
        var only = Assert.Single(hooks.EnumerateObject().ToList());
        Assert.Equal("SessionStart", only.Name);
        Assert.Contains(LaunchFiles.StartedSuffix, only.Value[0].GetProperty("command").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Attended_antigravity_open_with_root_worktree_falls_back_to_empty_settings_json()
    {
        var (stages, request) = Setup("root-wt", LaunchMode.Open, opening: null);

        var built = await stages.Request(request with { Worktree = "/" }, chosenSession: null, Token);

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        var loginDir = built.Value.Login!.Handle.Value;
        Assert.Equal("{}\n", await File.ReadAllTextAsync(Path.Combine(loginDir, "antigravity-cli", "settings.json"), Token));
    }

    private (SandboxLaunchStages Stages, LaunchRequest Request) Setup(string name, LaunchMode mode, string? opening, SessionId? resume = null)
    {
        var ownerHome = Path.Combine(_temp.Path, "owner-" + name);
        var sindriHome = Path.Combine(_temp.Path, "sindri-" + name);
        _ = Directory.CreateDirectory(Path.Combine(ownerHome, ".gemini", "antigravity-cli"));
        File.WriteAllText(
            Path.Combine(ownerHome, ".gemini", "antigravity-cli", "antigravity-oauth-token"),
            $$$"""{"token":{"access_token":"tok","expiry":"{{{_clock.GetUtcNow().AddHours(2):O}}}"}}""");

        var inputs = new SandboxLaunchStagesTests.StubInputs(_temp.Path)
        {
            Form = PolicyForm.Antigravity,
            HostOverride = SandboxRequests.Host with { Home = ownerHome, SindriHome = sindriHome },
        };
        var source = new OwnerCopyCredentialSource(new OwnerCopyOptions(ownerHome, sindriHome), _clock);
        var registry = new LaunchSandboxRegistry(new EgressService(
            new FakeEgressResolver(new Dictionary<string, System.Net.IPAddress[]>(StringComparer.Ordinal)),
            new FakeEgressDialer(), static _ => "/nonexistent/socat", Path.Combine(_temp.Path, "run-" + name)));
        var tokens = new FakeAgentTokenSource(Results.Success(new AgentToken("ghs_first", KnownInstants.Epoch.AddHours(1))));
        var stages = new SandboxLaunchStages(
            new SandboxLaunchStagesTests.NoProfile(), new SandboxLaunchStagesTests.EmptyLearn(), [source], inputs, registry, _clock,
            new AgentTokenRenewal(tokens, _clock));
        var request = new LaunchRequest(
            A.FirstLaunchId, A.FirstItemId, AgentId.From("antigravity"), mode, Attended: true, "/work/web",
            Instance: null, Worktree: "/work/web/.claude/worktrees/sindri-open-" + A.FirstLaunchId.Value, Step: null, Run: null, Resume: resume)
        {
            Opening = opening,
        };
        return (stages, request);
    }
}

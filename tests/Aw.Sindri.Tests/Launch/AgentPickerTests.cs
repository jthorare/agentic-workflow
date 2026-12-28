using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.StartSession;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The agent of a start that names none (issue 7145): the first of the agreed order that this computer may use and that can start.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentPickerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly FakeStartChecks _checks = new();
    private readonly SliceHarness _slice = new();

    // listed in another order than the agreed one, so a pick by the catalog's order is seen
    private readonly AgentCatalog _catalog = new([AgentEntries.Codex, AgentEntries.ClaudeCode, AgentEntries.Antigravity]);

    private ValueTask<Result<AgentPick>> First() => new AgentPicker(_catalog, _checks, _slice.Profiles).First(Token);

    private async Task Use(string use) => _ = await _slice.Profiles.Save(Loaded(use), Token);

    private static LoadedProfile Loaded(string use) =>
        new(new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings { Use = use })), ProfileHash.From(new string('a', 64)), "/home/profile.yaml");

    [Fact]
    public async Task With_all_three_ready_and_no_key_Antigravity_is_taken()
    {
        var pick = (await First()).Value;

        Assert.Equal("antigravity", pick.Agent.Value);
        Assert.Null(pick.Why);
    }

    [Fact]
    public async Task With_the_key_set_to_claude_code_Claude_Code_is_taken_and_nobody_is_blamed()
    {
        await Use("claude-code");

        var pick = (await First()).Value;

        Assert.Equal("claude-code", pick.Agent.Value);
        Assert.Null(pick.Why);
    }

    [Fact]
    public async Task The_order_decides_and_not_the_order_in_the_key()
    {
        await Use("codex, claude-code");

        Assert.Equal("claude-code", (await First()).Value.Agent.Value);
    }

    [Fact]
    public async Task An_agent_that_cannot_start_is_skipped_with_its_reason()
    {
        _ = _checks.NotInstalled.Add("antigravity");
        _ = _checks.NotSignedIn.Add("claude-code");

        var pick = (await First()).Value;

        Assert.Equal("codex", pick.Agent.Value);
        Assert.Equal("Antigravity is not installed, Claude Code is not signed in, so Codex was taken.", pick.Why);
    }

    [Fact]
    public async Task When_none_can_start_the_error_names_each_reason_and_the_key()
    {
        await Use("claude-code");
        _checks.SignedIn = false;

        var refused = (await First()).Error;

        Assert.Equal("SND-LAUNCH-003", refused.Code);
        Assert.Contains("Claude Code is not signed in", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Codex", refused.Message, StringComparison.Ordinal);
        Assert.Contains("workflow.agent.use", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "codex", true)]
    [InlineData("claude-code", "codex", false)]
    [InlineData("claude-code", "claude-code", true)]
    [InlineData("antigravity,codex", "codex", true)]
    public void The_key_says_which_agents_this_computer_may_use(string? use, string agent, bool allowed)
    {
        var profile = use is null ? null : Loaded(use).Profile;

        Assert.Equal(allowed, AgentUse.Allows(profile, AgentId.From(agent)));
        Assert.Equal(allowed, AgentUse.Refusal(profile, AgentId.From(agent)) is null);
    }

    [Theory]
    [InlineData("claude-code", true)]
    [InlineData("antigravity, claude-code, codex", true)]
    [InlineData("", false)]
    [InlineData("claude-code,,codex", false)]
    [InlineData("Claude Code", false)]
    public void The_key_is_agent_names_with_commas_between_them(string use, bool valid) =>
        Assert.Equal(valid, ModelKeyRules.Shape(new WorkflowAgentSettings { Use = use }) is null);

    [Fact]
    public void A_name_that_is_no_agent_is_refused_with_the_key()
    {
        var refused = ModelKeyRules.Check(new WorkflowAgentSettings { Use = "claude-code, cloude" }, [.. _catalog.All.Select(static a => a.Id)], states: null);

        Assert.Equal("SND-MODEL-001", refused?.Code);
        Assert.Contains("workflow.agent.use", refused!.Message, StringComparison.Ordinal);
    }
}

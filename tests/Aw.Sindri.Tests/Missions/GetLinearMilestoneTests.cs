using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Missions;

/// <summary>Read-only GET /sindri/linear/milestones/{milestone} service and fencing (issue 6110).</summary>
[Lane(TestLane.Unit)]
public sealed class GetLinearMilestoneTests
{
    private const string MilestoneId = "11111111-1111-4111-8111-111111111111";
    private static readonly JsonSerializerOptions _json = SindriJson.CreateOptions();

    private readonly SliceHarness _slice = new();
    private readonly InMemoryProfiles _profiles = new();
    private readonly FakeLinearMilestoneReads _reads = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async ValueTask<GetLinearMilestoneService> Service(bool withLinear = true, bool sessionsEnabled = true)
    {
        var contextJson = withLinear
            ? string.Concat("""{"sessions":{"enabled":""", sessionsEnabled ? "true" : "false", """},"sources":{"linear":{"url":"https://linear.fake/graphql","token":"env:LINEAR_KEY","teams":["ENG"]}}}""")
            : "{}";
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Context: JsonDocument.Parse(contextJson).RootElement.Clone());
        _profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
        _ = await _profiles.Save(_profiles.Live.Value, Token);
        return new GetLinearMilestoneService(_slice.Callers, new LinearScopes(_profiles, _slice.Callers), _reads);
    }

    private static LinearMilestoneView SeedMilestone() =>
        new(
            ExternalId.From(MilestoneId),
            "Ship checkout",
            "Checkout",
            [new LinearMilestoneIssue(LinearIssueKey.Parse("ENG-1").Value, "S1: Schema", "Done", "completed")],
            "2026-04-15")
        {
            ProjectUrl = "https://linear.app/acme/project/checkout",
        };

    [Fact]
    public async Task The_owner_reads_a_milestone_and_its_issues()
    {
        _reads.Seed(SeedMilestone());
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var service = await Service();

        var result = await service.Handle(new GetLinearMilestoneRequest("linear:milestone/" + MilestoneId), Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : "");
        Assert.Equal(("linear:milestone/" + MilestoneId, "Ship checkout", "Checkout", "2026-04-15"),
            (result.Value.Milestone.Key, result.Value.Milestone.Name, result.Value.Milestone.Project, result.Value.Milestone.TargetDate));
        var issue = Assert.Single(result.Value.Issues);
        Assert.Equal(("ENG-1", "S1: Schema", "Done", "completed"), (issue.Key, issue.Title, issue.State, issue.StateType));
        Assert.Single(_reads.Calls);
    }

    [Fact]
    public async Task A_service_caller_is_refused_before_Linear_is_read()
    {
        _reads.Seed(SeedMilestone());
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build() with { Class = CallerClass.Service });
        var service = await Service();

        var result = await service.Handle(new GetLinearMilestoneRequest(MilestoneId), Token);

        Assert.Equal("SND-AUTH-002", result.Error.Code);
        Assert.Empty(_reads.Calls);
    }

    [Fact]
    public async Task A_read_that_stopped_at_the_issue_limit_says_so()
    {
        _reads.Seed(SeedMilestone() with { HasMoreIssues = true });
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var service = await Service();

        var result = await service.Handle(new GetLinearMilestoneRequest(MilestoneId), Token);

        Assert.True(result.Value.HasMoreIssues);
    }

    [Fact]
    public async Task A_malformed_milestone_key_is_refused_without_calling_Linear()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var service = await Service();

        var result = await service.Handle(new GetLinearMilestoneRequest("linear:project/not-a-milestone"), Token);

        Assert.True(result.IsError);
        Assert.Equal("SND-CLI-003", result.Error.Code);
        Assert.Empty(_reads.Calls);
    }

    [Fact]
    public async Task A_missing_milestone_returns_SND_LINEAR_005()
    {
        using var entered = _slice.Callers.Enter(A.Caller().Human().Build());
        var service = await Service();

        var result = await service.Handle(new GetLinearMilestoneRequest(MilestoneId), Token);

        Assert.True(result.IsError);
        Assert.Equal("SND-LINEAR-005", result.Error.Code);
    }

    [Fact]
    public async Task A_session_is_refused_when_context_sessions_are_disabled()
    {
        _reads.Seed(SeedMilestone());
        using var entered = _slice.Callers.Enter(A.Caller().Launched().InRepo("web").Build());
        var service = await Service(sessionsEnabled: false);

        var result = await service.Handle(new GetLinearMilestoneRequest(MilestoneId), Token);

        Assert.True(result.IsError);
        Assert.Equal("SND-CONTEXT-020", result.Error.Code);
        Assert.Empty(_reads.Calls);
    }

    [Fact]
    public void FencePlan_LinearMilestone_fences_all_Linear_text_and_keeps_keys_plain()
    {
        var response = new LinearMilestoneResponse(
            new MissionMilestone("linear:milestone/" + MilestoneId, "Ship checkout", "Checkout", TargetDate: "2026-04-15"),
            [new MissionStageIssue("ENG-1", "S1: Schema", "In Progress", "started")]);
        using var doc = JsonDocument.Parse(AwJson.Serialize(response, _json));

        var fenced = McpFencing.Apply(doc.RootElement, FencePlan.LinearMilestone);

        Assert.Equal("linear:milestone/" + MilestoneId, fenced.GetProperty("milestone").GetProperty("key").GetString());
        Assert.Contains("<untrusted source=\"sindri:linear\"", fenced.GetProperty("milestone").GetProperty("name").GetString(), StringComparison.Ordinal);
        Assert.Contains("<untrusted source=\"sindri:linear\"", fenced.GetProperty("milestone").GetProperty("project").GetString(), StringComparison.Ordinal);
        Assert.Equal("ENG-1", fenced.GetProperty("issues")[0].GetProperty("key").GetString());
        Assert.Contains("<untrusted source=\"sindri:linear\"", fenced.GetProperty("issues")[0].GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Contains("<untrusted source=\"sindri:linear\"", fenced.GetProperty("issues")[0].GetProperty("state").GetString(), StringComparison.Ordinal);
    }
}

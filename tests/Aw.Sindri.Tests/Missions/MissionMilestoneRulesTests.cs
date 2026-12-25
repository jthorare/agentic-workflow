using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host;

namespace Aw.Sindri.Tests.Missions;

/// <summary>Pure mission-to-Linear-milestone parsing, stage matching, state drift, and wire JSON shape (issue 6110).</summary>
[Lane(TestLane.Unit)]
public sealed class MissionMilestoneRulesTests
{
    private const string Id = "msn_00000000000000000000000001";
    private const string RawMilestone = "11111111-1111-4111-8111-111111111111";
    private static readonly JsonSerializerOptions _json = SindriJson.CreateOptions();

    [Theory]
    [InlineData("linear:milestone/11111111-1111-4111-8111-111111111111", true, RawMilestone)]
    [InlineData("11111111-1111-4111-8111-111111111111", true, RawMilestone)]
    [InlineData("  linear:milestone/abc-123  ", true, "abc-123")]
    [InlineData("", false, "")]
    [InlineData("linear:milestone/", false, "")]
    [InlineData("linear:project/11111111-1111-4111-8111-111111111111", false, "")]
    [InlineData("has space", false, "")]
    public void TryParseKey_reads_prefixed_and_plain_ids_and_rejects_bad_values(string input, bool expected, string expectedKey)
    {
        var ok = MissionMilestoneRules.TryParseKey(input, out var rawKey);

        Assert.Equal((expected, expectedKey), (ok, rawKey));
    }

    [Theory]
    [InlineData("S1", "Schema", "S1: Schema", true)]
    [InlineData("S1", "Schema", "[S1] Schema changes", true)]
    [InlineData("S1", "Schema", "S1 - Schema", true)]
    [InlineData("S1", "Schema", "S10: Unrelated stage", false)]
    [InlineData("S2", "Server routes", "server routes", true)]
    [InlineData("S2", "Server routes", "Other work", false)]
    public void MatchesStage_matches_by_stage_prefix_or_exact_title(string stage, string stageTitle, string issueTitle, bool expected) =>
        Assert.Equal(expected, MissionMilestoneRules.MatchesStage(StageId.From(stage), stageTitle, issueTitle));

    [Theory]
    [InlineData(MissionStageState.Waiting, "unstarted", false)]
    [InlineData(MissionStageState.Waiting, "backlog", false)]
    [InlineData(MissionStageState.Waiting, "started", true)]
    [InlineData(MissionStageState.Running, "started", false)]
    [InlineData(MissionStageState.PrOpen, "started", false)]
    [InlineData(MissionStageState.PrOpen, "completed", true)]
    [InlineData(MissionStageState.Merged, "completed", false)]
    [InlineData(MissionStageState.Merged, "started", true)]
    [InlineData(MissionStageState.Running, null, false)]
    public void IsStateDrifted_flags_when_Linear_and_Sindri_disagree(MissionStageState state, string? linearType, bool expected) =>
        Assert.Equal(expected, MissionMilestoneRules.IsStateDrifted(state, linearType));

    [Fact]
    public void MatchStages_attaches_each_issue_once_preserves_order_and_marks_drift()
    {
        MissionStageRow[] stages =
        [
            Stage("S1", "Schema", 1, MissionStageState.Merged),
            Stage("S2", "Server", 2, MissionStageState.Running),
            Stage("S3", "Screen", 3, MissionStageState.Waiting),
        ];
        MissionStageIssue[] issues =
        [
            new("ENG-1", "S1: Schema", "Done", "completed"),
            new("ENG-2", "Server", "Todo", "unstarted"),
        ];

        var matched = MissionMilestoneRules.MatchStages(stages, issues);

        Assert.Equal(["S1", "S2", "S3"], matched.Select(static s => s.Stage.Value), StringComparer.Ordinal);
        Assert.Equal(("ENG-1", false), (matched[0].Issue?.Key, matched[0].Issue?.Drifted));
        Assert.Equal(("ENG-2", true), (matched[1].Issue?.Key, matched[1].Issue?.Drifted));
        Assert.Null(matched[2].Issue);
    }

    [Fact]
    public void MissionRow_and_stage_serialize_milestone_and_issue_fields_when_present()
    {
        var milestone = new MissionMilestone(MissionMilestoneRules.KeyPrefix + RawMilestone, "Ship checkout", "Checkout", "https://linear.app/acme/project/checkout", "2026-04-15");
        var row = new MissionRow(MissionId.From(Id), "acme/web", "Ship it", MissionState.Building, 1, 3, 1, 2, 0) { Milestone = milestone };
        var stage = Stage("S1", "Schema", 1, MissionStageState.Merged) with
        {
            Issue = new MissionStageIssue("ENG-1", "S1: Schema", "In Progress", "started", Drifted: true),
        };

        var json = JsonSerializer.Serialize(new MissionResponse(row, [stage]), _json);

        Assert.Contains("\"milestone\":{\"key\":\"linear:milestone/11111111-1111-4111-8111-111111111111\",\"name\":\"Ship checkout\",\"project\":\"Checkout\",\"url\":\"https://linear.app/acme/project/checkout\",\"targetDate\":\"2026-04-15\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"issue\":{\"key\":\"ENG-1\",\"title\":\"S1: Schema\",\"state\":\"In Progress\",\"stateType\":\"started\",\"drifted\":true}", json, StringComparison.Ordinal);
    }

    private static MissionStageRow Stage(string id, string title, int wave, MissionStageState state) =>
        new(StageId.From(id), title, wave, [], state, 1, CardMerge.Me, CardMerge.Me);
}

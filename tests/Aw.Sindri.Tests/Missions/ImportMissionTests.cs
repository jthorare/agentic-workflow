using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host.Missions;
using Aw.Sindri.Testing;
using static Aw.Sindri.Tests.Missions.MissionPacketFixture;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Unit)]
public sealed class ImportMissionTests
{
    private static async Task<Result<MissionImported>> Import(ImportMissionRequest request) =>
        await new ImportMissionService(new MissionPlanReader(), new FakeMissionStore()).Handle(request, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Hand_written_packet_imports()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Waves[StageId.From("S2")]);
        Assert.Equal(["S1", "S2"], result.Value.Cards.Select(static c => c.Stage.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Import_never_sets_merge()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), mergeSuggest: "auto"));

        Assert.All(result.Value.Cards, static c => Assert.Equal((CardMerge.Me, null), (c.Merge, c.MergeSetBy)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("[]")]
    [InlineData("""[{"metric":"Feels calm","baseline":"busy","target":"calm","kind":"subjective"}]""")]
    public async Task A_mission_that_nothing_measures_is_refused(string? criteria)
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), criteria: criteria));

        Assert.True(result.IsError);
        Assert.Equal("SND-MISSION-016", result.Error.Code);
        Assert.Contains("plan/mission.json", result.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("liveDelivery")]
    [InlineData("sprawl")]
    [InlineData("performance")]
    public async Task A_mission_that_leaves_out_or_softens_a_part_of_the_audit_is_refused(string part)
    {
        var whole = MissionPacketFixture.Criteria;
        string[] broken =
        [
            whole.Replace($",\"audit\":\"{part}\"", string.Empty, StringComparison.Ordinal),
            whole.Replace($"\"kind\":\"objective\",\"audit\":\"{part}\"", $"\"kind\":\"subjective\",\"audit\":\"{part}\"", StringComparison.Ordinal),
        ];
        foreach (var criteria in broken)
        {
            var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), criteria: criteria));

            Assert.True(result.IsError);
            Assert.Equal("SND-MISSION-017", result.Error.Code);
            Assert.Contains(part, result.Error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_audit_alone_does_not_say_what_the_mission_changes()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), criteria: "[" + MissionPacketFixture.Audit + "]"));

        Assert.True(result.IsError);
        Assert.Equal("SND-MISSION-016", result.Error.Code);
    }

    [Theory]
    [InlineData("""[{"metric":" ","baseline":"3","target":"1","kind":"objective"}]""", "proofCriteria[0]")]
    [InlineData("""[null]""", "proofCriteria[0]")]
    [InlineData("""[{"metric":"Steps","baseline":"3","target":"1","kind":"maybe"}]""", "plan/mission.json")]
    [InlineData("""[{"metric":"Steps","baseline":"3","target":"1","kind":"objective","checkCommand":"rm -rf /"}]""", "plan/mission.json")]
    public async Task A_proof_criterion_that_says_nothing_or_too_much_is_named(string criteria, string place)
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), criteria: criteria));

        Assert.True(result.IsError);
        Assert.Equal("SND-MISSION-015", result.Error.Code);
        Assert.Contains(place, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_objective_criterion_is_enough_and_a_subjective_one_may_stand_beside_it()
    {
        var both = """[{"metric":"Steps","baseline":"3","target":"1","kind":"objective","displayCheckHint":"touch /tmp/never"},{"metric":"Feels calm","baseline":"busy","target":"calm","kind":"subjective"},""" + MissionPacketFixture.Audit + "]";

        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), criteria: both));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Import_refuses_cycle()
    {
        var result = await Import(Request(Task("S1", "\"S2\"", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsError);
        Assert.Equal("SND-MISSION-015", result.Error.Code);
        Assert.Contains("PKT-GRAPH-002", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_tasks_with_one_id_are_refused_and_named()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S1", "", "\"src/b.cs\"")));

        Assert.True(result.IsError);
        Assert.Equal("SND-MISSION-015", result.Error.Code);
        Assert.Contains("two tasks share the id S1", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_allows_a_listed_shared_file()
    {
        var both = "\"src/Usage.cs\"";

        var result = await Import(Request(Task("S1", "", both), Task("S2", "", both), shared: ["src/Usage.cs"]));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Overlap_refusal_names_both_stages_file_and_key()
    {
        var both = "\"src/a.cs\"";

        var result = await Import(Request(Task("S1", "", both), Task("S2", "", both), shared: ["src/Usage.cs"]));

        Assert.True(result.IsError);
        Assert.All(["S1", "S2", "src/a.cs", "missions.sharedFiles"], part => Assert.Contains(part, result.Error.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Missing_plan_files_are_named()
    {
        var request = Valid() with { PlanFiles = new Dictionary<string, string>(StringComparer.Ordinal) };

        await Refused(request, "SND-MISSION-015", "plan/tasks.json", "plan/mission.json", "plan/decisions.json");
    }

    [Fact]
    public async Task Wrong_field_is_refused_with_its_file_and_path() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"cards":{}}"""), "SND-MISSION-015", "plan/mission.json", "goal");

    // schemas/packets/mission-decisions.schema.json, not the unrelated decisions.schema.json.
    [Fact]
    public async Task Wrong_decisions_file_names_the_mission_decisions_schema() =>
        await Refused(With("plan/decisions.json", """{"schemaVersion":1}"""), "SND-MISSION-015", "plan/decisions.json", "mission-decisions.schema.json");

    [Fact]
    public async Task Stage_without_a_card_is_refused() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"goal":"g","cards":{"S1":"prs/pr-01.md"}}"""), "SND-MISSION-015", "S2", "cards.S2");

    [Fact]
    public async Task Card_path_outside_the_packet_is_refused() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"goal":"g","cards":{"S1":"prs/pr-01.md","S2":"../secret.md"}}"""), "SND-MISSION-015", "S2");

    [Fact]
    public async Task Null_task_is_refused_before_graph_checks() =>
        await Refused(With("plan/tasks.json", """{"schemaVersion":1,"workstreams":[],"tasks":[null]}"""),
            "SND-MISSION-015", "plan/tasks.json");

    [Theory]
    [InlineData("null")]
    [InlineData("""{"id":" ","text":"ok"}""")]
    [InlineData("""{"id":"D1","text":" "}""")]
    public async Task Invalid_decision_is_refused(string decision) =>
        await Refused(With("plan/decisions.json", $$"""{"schemaVersion":1,"decisions":[{{decision}}]}"""),
            "SND-MISSION-015", "plan/decisions.json", "decisions[0]");

    [Theory]
    [InlineData("""{"S1":null,"S2":"prs/pr-02.md"}""", "cards.S1")]
    [InlineData("""{"S1":"prs/pr-01.md","S2":"prs/pr-02.md","bad":"extra.md"}""", "cards.bad")]
    public async Task Invalid_card_entry_is_refused(string cards, string field) =>
        await Refused(With("plan/mission.json", $$"""{"schemaVersion":1,"goal":"g","cards":{{cards}}}"""),
            "SND-MISSION-015", "plan/mission.json", field);

    [Fact]
    public async Task Invalid_unused_merge_suggestion_is_refused() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"goal":"g","cards":{},"mergeSuggest":{"S3":"yes"}}"""),
            "SND-MISSION-015", "mergeSuggest.S3");

    [Fact]
    public async Task Card_limit_counts_utf8_bytes()
    {
        var atLimit = new string('é', 32 * 1024);

        var result = await Import(With("prs/pr-01.md", atLimit));

        Assert.True(result.IsSuccess);
        await Refused(With("prs/pr-01.md", atLimit + "a"), "SND-MISSION-015", "cards.S1", "64 KiB");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"objective":[]}""")]
    [InlineData("""{"objective":["  "]}""")]
    [InlineData("""{"objective":[],"subjective":["HIG polish"]}""")]
    public async Task Stage_without_objective_proof_is_refused(string? proof)
    {
        var request = Request(Task("S1", "", "\"src/a.cs\"", proof), Task("S2", "\"S1\"", "\"src/b.cs\""));

        await Refused(request, "SND-MISSION-015", "S1", "proofOfCompletion.objective");
    }

    [Fact]
    public async Task Stage_with_objective_and_subjective_proof_imports()
    {
        const string Proof = """{"objective":["heavy --light dotnet test --project tests/Aw.Sindri.Tests"],"subjective":["Verify overlay spacing at 390px"]}""";

        var result = await Import(Request(Task("S1", "", "\"src/a.cs\"", Proof), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("""{"objective":[null]}""")]
    [InlineData("""{"objective":["dotnet test"],"subjective":[null]}""")]
    public async Task Null_proof_entry_is_refused(string proof)
    {
        var request = Request(Task("S1", "", "\"src/a.cs\"", proof), Task("S2", "\"S1\"", "\"src/b.cs\""));

        await Refused(request, "SND-MISSION-015", "plan/tasks.json");
    }

    private static ImportMissionRequest Valid() => Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "", "\"src/b.cs\""));

    private static ImportMissionRequest With(string file, string text)
    {
        var request = Valid();
        return request with { PlanFiles = new Dictionary<string, string>(request.PlanFiles, StringComparer.Ordinal) { [file] = text } };
    }

    private static async Task Refused(ImportMissionRequest request, string code, params string[] parts)
    {
        var result = await Import(request);

        Assert.True(result.IsError);
        Assert.Equal(code, result.Error.Code);
        Assert.All(parts, part => Assert.Contains(part, result.Error.Message, StringComparison.Ordinal));
    }
}

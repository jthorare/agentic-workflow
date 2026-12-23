using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host.Missions;
using static Aw.Sindri.Tests.Missions.MissionPacketFixture;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Unit)]
public sealed class ImportMissionTests
{
    private static async System.Threading.Tasks.Task<Aw.Kernel.Result<MissionImported>> Import(ImportMissionRequest request) =>
        await new ImportMissionService(new MissionPlanReader(), new FakeMissionStore()).Handle(request, TestContext.Current.CancellationToken);

    [Fact]
    public async System.Threading.Tasks.Task Hand_written_packet_imports()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Waves[StageId.From("S2")]);
        Assert.Equal(["S1", "S2"], result.Value.Cards.Select(static c => c.Stage.Value));
    }

    [Fact]
    public async System.Threading.Tasks.Task Import_never_sets_merge()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), mergeSuggest: "auto"));

        Assert.All(result.Value.Cards, static c => Assert.Equal((CardMerge.Me, null), (c.Merge, c.MergeSetBy)));
    }

    [Fact]
    public async System.Threading.Tasks.Task Import_refuses_cycle()
    {
        var result = await Import(Request(Task("S1", "\"S2\"", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsError);
        Assert.Equal("SND-MISSION-015", result.Error.Code);
        Assert.Contains("PKT-GRAPH-002", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async System.Threading.Tasks.Task Import_allows_a_listed_shared_file()
    {
        var both = "\"src/Usage.cs\"";

        var result = await Import(Request(Task("S1", "", both), Task("S2", "", both), shared: ["src/Usage.cs"]));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async System.Threading.Tasks.Task Overlap_refusal_names_both_stages_file_and_key()
    {
        var both = "\"src/a.cs\"";

        var result = await Import(Request(Task("S1", "", both), Task("S2", "", both), shared: ["src/Usage.cs"]));

        Assert.True(result.IsError);
        Assert.All(["S1", "S2", "src/a.cs", "missions.sharedFiles"], part => Assert.Contains(part, result.Error.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async System.Threading.Tasks.Task Missing_plan_files_are_named()
    {
        var request = Valid() with { PlanFiles = new Dictionary<string, string>(StringComparer.Ordinal) };

        await Refused(request, "SND-MISSION-015", "plan/tasks.json", "plan/mission.json", "plan/decisions.json");
    }

    [Fact]
    public async System.Threading.Tasks.Task Wrong_field_is_refused_with_its_file_and_path() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"cards":{}}"""), "SND-MISSION-015", "plan/mission.json", "goal");

    // schemas/packets/mission-decisions.schema.json, not the unrelated decisions.schema.json.
    [Fact]
    public async System.Threading.Tasks.Task Wrong_decisions_file_names_the_mission_decisions_schema() =>
        await Refused(With("plan/decisions.json", """{"schemaVersion":1}"""), "SND-MISSION-015", "plan/decisions.json", "mission-decisions.schema.json");

    [Fact]
    public async System.Threading.Tasks.Task Stage_without_a_card_is_refused() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"goal":"g","cards":{"S1":"prs/pr-01.md"}}"""), "SND-MISSION-015", "S2", "cards.S2");

    [Fact]
    public async System.Threading.Tasks.Task Card_path_outside_the_packet_is_refused() =>
        await Refused(With("plan/mission.json", """{"schemaVersion":1,"goal":"g","cards":{"S1":"prs/pr-01.md","S2":"../secret.md"}}"""), "SND-MISSION-015", "S2");

    [Fact]
    public async System.Threading.Tasks.Task Example_packet_imports()
    {
        var root = Path.Combine(RepoRoot(), "tests", "fixtures", "missions", "example");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), File.ReadAllText, StringComparer.Ordinal);

        var result = await Import(new("owner/repo", files, RepoFiles, []));

        Assert.True(result.IsSuccess);
    }

    private static ImportMissionRequest Valid() => Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "", "\"src/b.cs\""));

    private static ImportMissionRequest With(string file, string text)
    {
        var request = Valid();
        return request with { PlanFiles = new Dictionary<string, string>(request.PlanFiles, StringComparer.Ordinal) { [file] = text } };
    }

    private static async System.Threading.Tasks.Task Refused(ImportMissionRequest request, string code, params string[] parts)
    {
        var result = await Import(request);

        Assert.True(result.IsError);
        Assert.Equal(code, result.Error.Code);
        Assert.All(parts, part => Assert.Contains(part, result.Error.Message, StringComparison.Ordinal));
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }
}

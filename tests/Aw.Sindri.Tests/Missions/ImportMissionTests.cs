using Aw.Kernel.Testing;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using static Aw.Sindri.Tests.Missions.MissionPacketFixture;

namespace Aw.Sindri.Tests.Missions;

[Lane(TestLane.Unit)]
public sealed class ImportMissionTests
{
    private static async Task<Aw.Kernel.Result<MissionImported>> Import(ImportMissionRequest request) =>
        await new ImportMissionService().Handle(request, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Hand_written_packet_imports()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Waves["S2"]);
        Assert.Equal(["S1", "S2"], result.Value.Cards.Select(static c => c.Stage));
    }

    [Fact]
    public async Task Import_never_sets_merge()
    {
        var result = await Import(Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\""), mergeSuggest: "auto"));

        Assert.All(result.Value.Cards, static c => Assert.Equal((CardMerge.Me, null), (c.Merge, c.MergeSetBy)));
    }

    [Fact]
    public async Task Import_refuses_cycle()
    {
        var result = await Import(Request(Task("S1", "\"S2\"", "\"src/a.cs\""), Task("S2", "\"S1\"", "\"src/b.cs\"")));

        Assert.True(result.IsError);
        Assert.Contains("PKT-GRAPH-002", result.Error.Message, StringComparison.Ordinal);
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
    public async Task Packet_without_stage_file_is_refused_with_missing_keys()
    {
        var request = Request(Task("S1", "", "\"src/a.cs\""), Task("S2", "", "\"src/b.cs\""))
            with { PlanFiles = new Dictionary<string, string>(StringComparer.Ordinal) };

        var result = await Import(request);

        Assert.True(result.IsError);
        Assert.All(["plan/tasks.json", "plan/mission.json"], part => Assert.Contains(part, result.Error.Message, StringComparison.Ordinal));
    }
}

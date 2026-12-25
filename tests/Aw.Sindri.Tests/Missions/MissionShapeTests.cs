using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;
using Aw.Sindri.Host;

namespace Aw.Sindri.Tests.Missions;

/// <summary>What a client of the mission routes reads: the names on the wire. Screens and the phone are built against these.</summary>
[Lane(TestLane.Unit)]
public sealed class MissionShapeTests
{
    private const string Id = "msn_00000000000000000000000001";
    private static readonly JsonSerializerOptions _json = SindriJson.CreateOptions();

    private static MissionRow Row => new(MissionId.From(Id), "acme/web", "Ship it", MissionState.Replanning, 1, 7, 2, 5, 3);

    [Fact]
    public void A_full_answer_names_every_field()
    {
        var mission = Row with { Board = BoardId.From("brd-1"), ProposedRevision = 2, Cap = 1, RedMain = new MissionRedMain("acme/web#7", "build") };
        var stage = new MissionStageRow(StageId.From("S2"), "Server", 2, [StageId.From("S1")], MissionStageState.PrOpen, 1, CardMerge.Auto, CardMerge.Me)
        {
            MergeSetBy = "human:sam",
            Card = BoardCardId.From("crd-1"),
            Pull = "acme/web#8",
            Why = "checks fail",
        };

        Assert.Equal(
            """{"mission":{"id":"msn_00000000000000000000000001","repo":"acme/web","goal":"Ship it","state":"replanning","revision":1,"version":7,"merged":2,"total":5,"needsYou":3"""
            + ""","board":"brd-1","proposedRevision":2,"cap":1,"redMain":{"pull":"acme/web#7","check":"build"}},"""
            + """"stages":[{"stage":"S2","title":"Server","wave":2,"deps":["S1"],"state":"pr-open","attempt":1,"merge":"auto","suggested":"me","""
            + """"mergeSetBy":"human:sam","card":"crd-1","pull":"acme/web#8","why":"checks fail"}]}""",
            JsonSerializer.Serialize(new MissionResponse(mission, [stage]), _json));
    }

    [Fact]
    public void A_field_without_a_value_is_left_out_of_the_list()
    {
        Assert.Equal(
            """{"missions":[{"id":"msn_00000000000000000000000001","repo":"acme/web","goal":"Ship it","state":"replanning","revision":1,"version":7,"merged":2,"total":5,"needsYou":3}]}""",
            JsonSerializer.Serialize(new ListMissionsResponse([Row]), _json));
    }

    [Fact]
    public void Each_state_and_switch_has_its_wire_name()
    {
        Assert.Equal("""["planning","to-approve","building","paused","replanning","closing-checks","done","cancelled"]""", Names<MissionState>());
        Assert.Equal("""["waiting","running","pr-open","proven","merged","held","failed"]""", Names<MissionStageState>());
        Assert.Equal("""["me","auto"]""", Names<CardMerge>());
    }

    [Fact]
    public void A_number_is_not_a_state_or_a_switch()
    {
        Assert.Throws<JsonException>(static () => JsonSerializer.Deserialize<CardMerge>("1", _json));
        Assert.Throws<JsonException>(static () => JsonSerializer.Deserialize<MissionState>("0", _json));
        Assert.Throws<JsonException>(static () => JsonSerializer.Deserialize<MissionStageState>("0", _json));
    }

    private static string Names<TEnum>()
        where TEnum : struct, Enum =>
        "[" + string.Join(',', Enum.GetValues<TEnum>().Select(static value => JsonSerializer.Serialize(value, _json))) + "]";
}

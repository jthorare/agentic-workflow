using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.HomeRoutes;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.Home;

[Trait("Lane", "unit")]
public sealed class HomeRankerTests
{
    private const string Qa = "session:claude-code/qa000001";

    [Fact]
    public void Rank_orders_the_spec_4_2_example()
    {
        var ranked = HomeRanker.Compute(HomeFixture.Rows(), Edges(), HomeWeights.Default);

        Assert.Equal([HomeFixture.Meta, HomeFixture.Review, HomeFixture.Ready3099, HomeFixture.Ideas, HomeFixture.Ready3101, HomeFixture.Dm], Ids(ranked));
        Assert.Equal([3, 2, 2, 2, 1, 0], ranked.Select(static r => r.Rank.Blocks));
        Assert.Equal([4, 5, 5, 4, 5, 4], ranked.Select(static r => r.Rank.Weight));
        Assert.Equal([5, 1, 2, 4, 3, 6], ranked.Select(static r => r.Rank.SinceRank));
        Assert.Equal([1, 2, 3, 4, 5, 6], ranked.Select(static r => r.Rank.Position));
        Assert.Equal(["gh:ready:jthorare/agentic-workflow#3099", "gh:ready:jthorare/agentic-workflow#3101", "linear:issue:ENG-3040"], ranked[0].BlocksList.Select(static b => b.Id.Value));
        Assert.Equal(["item-of", "item-of", "closes"], ranked[0].BlocksList.Select(static b => b.Via));
    }

    [Fact]
    public void Rank_places_the_09_16_qa_row_between_ideas_and_ready_3101()
    {
        var rows = HomeFixture.Rows().Append(HomeFixture.Row(Qa, 7, kind: HomeKind.AgentAsking)).ToList();
        var edges = Edges().Append(new HomeEdge(Qa, "linear:issue:ENG-3102", HomeEdgeKind.Closes)).ToList();

        var ranked = HomeRanker.Compute(rows, edges, HomeWeights.Default);

        Assert.Equal([HomeFixture.Meta, HomeFixture.Review, HomeFixture.Ready3099, HomeFixture.Ideas, Qa, HomeFixture.Ready3101, HomeFixture.Dm], Ids(ranked));
        Assert.Equal(1, ranked[4].Rank.Blocks);
        Assert.Equal(6, ranked[4].Rank.Weight);
    }

    [Fact]
    public void Rank_cuts_the_walk_at_three_hops()
    {
        var ranked = HomeRanker.Compute([Row("a")], Chain("a", "b", "c", "d", "e"), HomeWeights.Default);

        Assert.Equal(3, ranked[0].Rank.Blocks);
        Assert.Equal(["x:b", "x:c", "x:d"], ranked[0].BlocksList.Select(static b => b.Id.Value));
    }

    [Fact]
    public void Rank_counts_a_dependent_reached_by_two_paths_once()
    {
        HomeEdge[] edges = [Edge("a", "b"), Edge("a", "c"), Edge("b", "d"), Edge("c", "d")];

        var ranked = HomeRanker.Compute([Row("a")], edges, HomeWeights.Default);

        Assert.Equal(3, ranked[0].Rank.Blocks);
        Assert.Equal(3, ranked[0].BlocksList.Count);
    }

    [Fact]
    public void Rank_ends_a_cycle_and_never_counts_the_row_itself()
    {
        var ranked = HomeRanker.Compute([Row("a"), Row("b")], [Edge("a", "b"), Edge("b", "c"), Edge("c", "a"), Edge("a", "a")], HomeWeights.Default);

        Assert.Equal(2, ranked.Single(static r => r.Id.Value == "x:a").Rank.Blocks);
        Assert.DoesNotContain(ranked.Single(static r => r.Id.Value == "x:a").BlocksList, static b => b.Id.Value == "x:a");
        Assert.Equal(2, ranked.Single(static r => r.Id.Value == "x:b").Rank.Blocks);
    }

    [Fact]
    public void Rank_caps_blocks_at_99_and_the_list_at_20()
    {
        var edges = Enumerable.Range(0, 120).Select(static i => Edge("a", "d" + i.ToString(CultureInfo.InvariantCulture))).ToList();

        var ranked = HomeRanker.Compute([Row("a")], edges, HomeWeights.Default);

        Assert.Equal(99, ranked[0].Rank.Blocks);
        Assert.Equal(20, ranked[0].BlocksList.Count);
    }

    [Fact]
    public void Rank_skips_a_done_dependent_and_counts_a_snoozed_one()
    {
        var rows = new[] { Row("a"), Row("b", HomeState.Done), Row("c", HomeState.Snoozed) };

        var ranked = HomeRanker.Compute(rows, [Edge("a", "b"), Edge("a", "c")], HomeWeights.Default);

        Assert.Equal(1, ranked.Single(static r => r.Id.Value == "x:a").Rank.Blocks);
    }

    [Fact]
    public void Rank_breaks_a_full_tie_by_since_and_then_id()
    {
        var older = Row("z", since: 1);
        var newer = Row("a", since: 2);
        var same = Row("b", since: 2);

        var ranked = HomeRanker.Compute([newer, same, older], [], HomeWeights.Default);

        Assert.Equal(["x:z", "x:a", "x:b"], Ids(ranked));
    }

    private static List<string> Ids(IReadOnlyList<HomeRow> rows) => [.. rows.Select(static r => r.Id.Value)];

    private static HomeRow Row(string name, HomeState state = HomeState.Open, int since = 1) =>
        HomeFixture.Row("x:" + name, since, state: state);

    private static HomeEdge Edge(string from, string to) => new("x:" + from, "x:" + to, HomeEdgeKind.Closes);

    private static List<HomeEdge> Chain(params string[] names) =>
        [.. names.Zip(names.Skip(1), static (a, b) => Edge(a, b))];

    private static List<HomeEdge> Edges()
    {
        var path = Path.Combine(SessionFixtures.Root, "tests", "fixtures", "home", "edges.json");
        var info = (JsonTypeInfo<HomeEdge>)SliceHarness.Json.GetTypeInfo(typeof(HomeEdge));
        return [.. JsonNode.Parse(File.ReadAllText(path))!["edges"]!.AsArray().Select(n => n.Deserialize(info)!)];
    }
}

using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Overrides;
using Aw.Context.Testing.Engine;

namespace Aw.Context.Tests.Map;

/// <summary>#4840: the key screen over a checked map and a scrubber, with no store: every place a key lives, and what the refusal says.</summary>
public sealed class MapKeyScreenTests
{
    private static readonly FakeScrubber _scrubber = new();

    [Fact, Trait("Lane", "unit")]
    public void A_clean_map_has_no_refusal() =>
        Assert.Null(MapKeyScreen.Check(Maps.Checked(Maps.Fixture()), _scrubber));

    [Fact, Trait("Lane", "unit")]
    public void An_edge_end_holding_a_secret_is_named_by_its_path()
    {
        var map = Maps.Checked(Maps.Fixture());
        var secret = Maps.Key($"code:src/{FakeScrubber.Secret}.ts");
        var edge = new GraphEdge(Maps.Key("code:src/layout/PaneResize.ts"), secret, EdgeType.Reads);
        var planted = map with { Graph = map.Graph with { Edges = [.. map.Graph.Edges, edge] } };

        var refusal = MapKeyScreen.Check(planted, _scrubber);

        Assert.Equal(ContextErrors.MapKeySecret.Code, refusal?.Code);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"edges[{map.Graph.Edges.Count}].to matches a scrub rule (fake)"), refusal?.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false, "target")]
    [InlineData(true, "other")]
    public void An_override_target_or_other_holding_a_secret_is_named_by_its_path(bool inOther, string field)
    {
        var map = Maps.Checked(Maps.Fixture());
        var secret = Maps.Key($"code:src/{FakeScrubber.Secret}.ts");
        var clean = Maps.Key("code:src/layout/PaneResize.ts");
        var row = new MapOverride(OverrideAction.Move, inOther ? clean : secret, "person", DateTimeOffset.UnixEpoch, Other: inOther ? secret : clean);
        var planted = map with { Overrides = [.. map.Overrides, row] };

        var refusal = MapKeyScreen.Check(planted, _scrubber);

        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"overrides[{map.Overrides.Count}].{field} matches a scrub rule (fake)"), refusal?.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeScrubber.Secret, refusal?.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_the_first_ten_problems_are_listed_and_the_rest_counted()
    {
        var map = Maps.Checked(Maps.Fixture());
        var nodes = Enumerable.Range(0, 12).Select(i => new GraphNode(Maps.Key(string.Create(CultureInfo.InvariantCulture, $"code:src/{FakeScrubber.Secret}{i}.ts")), "Planted")).ToList();
        var planted = map with { Graph = map.Graph with { Nodes = [.. map.Graph.Nodes, .. nodes] } };

        var refusal = MapKeyScreen.Check(planted, _scrubber);

        Assert.Contains("and 2 more", refusal?.Message, StringComparison.Ordinal);
    }
}

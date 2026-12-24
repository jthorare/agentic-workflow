using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.ImportMap;

/// <summary>#4840: the scrubbed string in any one text field of a map file is refused by import and preview, and never printed.</summary>
public sealed class ImportMapSecretFieldTests : IDisposable
{
    private const string BadPath = "/maps/secret-field.yaml";
    private readonly MapWorld _world = new();

    public static TheoryData<string> Places { get; } =
    [
        "nodes.key", "nodes.label", "nodes.attributes.value", "nodes.attributes.name", "nodes.evidence[0].record", "nodes.evidence[0].span",
        "edges.from", "edges.to", "edges.evidence[0].record", "edges.evidence[0].span",
        "decisions.quote", "decisions.wording",
        "overrides.label", "overrides.proposal.parent", "overrides.proposal.evidence[0].record", "overrides.proposal.evidence[0].span",
    ];

    public void Dispose() => _world.Dispose();

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Places))]
    public async Task A_secret_in_only_that_field_is_refused_and_never_printed(string place)
    {
        var path = Plant(place);

        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);
        var imported = await _world.Map.ImportMap(BadPath, new string('0', 64), MapWorld.Human, MapWorld.None);

        Assert.Equal(ContextErrors.MapKeySecret.Code, preview.Error.Code);
        Assert.Equal(ContextErrors.MapKeySecret.Code, imported.Error.Code);
        Assert.Contains($"{path} matches a scrub rule (fake)", imported.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeScrubber.Secret, imported.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await _world.Store.Versions(MapWorld.None)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_file_with_another_fault_is_refused_for_the_secret_and_the_key_is_not_quoted()
    {
        var map = Maps.Fixture();
        var twice = new GraphNode(Maps.Key($"code:src/{FakeScrubber.Secret}.ts"), "Planted");
        _world.Reader.Put(BadPath, map with { Nodes = [.. map.Nodes, twice, twice] }, "twice");

        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);

        Assert.Equal(ContextErrors.MapKeySecret.Code, preview.Error.Code);
        Assert.DoesNotContain(FakeScrubber.Secret, preview.Error.Message, StringComparison.Ordinal);
    }

    // why: a new property on one of these three fails here until it has a place above (and a rule in the screen) or is listed as holding no text
    [Theory, Trait("Lane", "unit")]
    [InlineData(typeof(GraphNode), "Key Label Provenance Confidence Evidence Attributes At EvidenceOrEmpty")]
    [InlineData(typeof(GraphEdge), "From To Type Provenance Confidence Evidence Order At Count EvidenceOrEmpty")]
    [InlineData(typeof(EvidenceRef), "Key Span")]
    public void Every_property_of_a_node_an_edge_and_evidence_is_accounted_for(Type type, string known) =>
        Assert.Equal(
            known.Split(' ').Order(StringComparer.Ordinal),
            type.GetProperties().Select(static p => p.Name).Order(StringComparer.Ordinal));

    /// <summary>Adds one node, edge, decision or override that holds the scrubbed string in <paramref name="place"/> only; returns the field the refusal must name.</summary>
    private string Plant(string place)
    {
        var map = Maps.Fixture();
        var at = place.IndexOf('.', StringComparison.Ordinal);
        var (list, field) = (place[..at], place[(at + 1)..]);
        var (changed, index) = list switch
        {
            "nodes" => (map with { Nodes = [.. map.Nodes, Node(field)] }, map.Nodes.Count),
            "edges" => (map with { Edges = [.. map.Edges ?? [], Edge(field)] }, map.Edges?.Count ?? 0),
            "decisions" => (map with { Decisions = [.. map.Decisions ?? [], Decision(field)] }, map.Decisions?.Count ?? 0),
            _ => (map with { Overrides = [.. map.Overrides ?? [], Override(field)] }, map.Overrides?.Count ?? 0),
        };
        _world.Reader.Put(BadPath, changed, $"planted {place}");
        return string.Create(CultureInfo.InvariantCulture, $"{list}[{index}].{Named(field)}");
    }

    private static string Named(string field) => field.StartsWith("attributes", StringComparison.Ordinal) ? "attributes" : field;

    private static GraphNode Node(string field) => new(
        Maps.Key(field == "key" ? $"code:src/{FakeScrubber.Secret}.ts" : "code:src/planted.ts"),
        field == "label" ? FakeScrubber.Secret : "Planted",
        Evidence: Evidence(field),
        Attributes: field switch
        {
            "attributes.value" => Json($$"""{"note":["{{FakeScrubber.Secret}}"]}"""),
            "attributes.name" => Json($$"""{"{{FakeScrubber.Secret}}":1}"""),
            _ => null,
        });

    private static GraphEdge Edge(string field)
    {
        var secret = Maps.Key($"code:src/{FakeScrubber.Secret}.ts");
        var clean = Maps.Key("code:src/layout/PaneResize.ts");
        return new GraphEdge(field == "from" ? secret : clean, field == "to" ? secret : clean, EdgeType.Reads, Evidence: Evidence(field));
    }

    private static DecisionRow Decision(string field) => new(
        RecordKey.From("linear:issue/PLANTED-1"),
        field == "quote" ? FakeScrubber.Secret : "a quote",
        field == "wording" ? FakeScrubber.Secret : "A wording");

    private static MapOverride Override(string field)
    {
        var clean = Maps.Key("code:src/layout/PaneResize.ts");
        var proposal = new ProposalPayload(
            "run-1",
            Maps.Fixture().Repo,
            NodeKind.Feature,
            field == "proposal.parent" ? Maps.Key($"code:src/{FakeScrubber.Secret}.ts") : null,
            Evidence(field.Replace("proposal.", string.Empty, StringComparison.Ordinal)));
        return new MapOverride(OverrideAction.Move, clean, "person", DateTimeOffset.UnixEpoch, Label: field == "label" ? FakeScrubber.Secret : null, Other: clean, Proposal: proposal);
    }

    private static IReadOnlyList<EvidenceRef>? Evidence(string field) => field switch
    {
        "evidence[0].record" => [new EvidenceRef(RecordKey.From($"repo:aw-split-panes/src/{FakeScrubber.Secret}.ts"))],
        "evidence[0].span" => [new EvidenceRef(RecordKey.From("linear:issue/PLANTED-1"), FakeScrubber.Secret)],
        _ => null,
    };

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}

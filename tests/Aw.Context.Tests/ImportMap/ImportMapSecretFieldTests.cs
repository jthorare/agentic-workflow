using System.Globalization;
using System.Text.Json;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Overrides;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.ImportMap;

/// <summary>#4840: the scrubbed string in any one field no answer cleans is refused by import and preview, and never printed.</summary>
public sealed class ImportMapSecretFieldTests : IDisposable
{
    private const string BadPath = "/maps/secret-field.yaml";
    private readonly MapWorld _world = new();

    public static TheoryData<string> Places { get; } =
    [
        "nodes.key", "nodes.attributes.value", "nodes.attributes.name", "nodes.evidence[0].record", "nodes.evidence[0].span",
        "edges.from", "edges.to", "edges.evidence[0].record", "edges.evidence[0].span",
        "aliases.alias", "aliases.target",
        "decisions.record",
        "overrides.target", "overrides.other", "overrides.rejection", "overrides.who",
        "overrides.proposal.run", "overrides.proposal.repo", "overrides.proposal.parent", "overrides.proposal.quote",
        "overrides.proposal.evidence[0].record", "overrides.proposal.evidence[0].span",
        "orphaned.key",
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

    // why: the name says the value is a secret, whatever the value looks like. The rule is the redactor's own, so
    // 'password_policy' counts too: it can't be told from a password by its value, and a rename fixes a refusal.
    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"password":"made-up-value"}""")]
    [InlineData("""{"token":"made-up-value"}""")]
    [InlineData("""{"api_key":"made-up-value"}""")]
    [InlineData("""{"auth":{"password":["made-up-value"]}}""")]
    [InlineData("""{"credentials":{"user":"made-up-value"}}""")]
    [InlineData("""{"password_policy":"made-up-value"}""")]
    public async Task A_value_under_an_attribute_named_like_a_secret_is_refused_and_never_printed(string attributes)
    {
        var index = PlantAttributes(attributes);

        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);
        var imported = await _world.Map.ImportMap(BadPath, new string('0', 64), MapWorld.Human, MapWorld.None);

        Assert.Equal(ContextErrors.MapKeySecret.Code, preview.Error.Code);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"nodes[{index}].attributes matches a scrub rule (secret-field)"), imported.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("made-up-value", imported.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await _world.Store.Versions(MapWorld.None)).Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"note":"made-up-value"}""")]
    [InlineData("""{"password":""}""")]
    [InlineData("""{"password_min_length":8}""")]
    public async Task An_attribute_that_holds_no_secret_text_is_not_refused(string attributes)
    {
        _ = PlantAttributes(attributes);

        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);

        Assert.True(preview.IsSuccess, preview.IsError ? preview.Error.Message : null);
    }

    // why: the owner's labels, quotes and wording are stored as written and cleaned on every answer (spec, "Stored text")
    [Theory, Trait("Lane", "unit")]
    [InlineData("nodes.label")]
    [InlineData("decisions.quote")]
    [InlineData("decisions.wording")]
    [InlineData("overrides.label")]
    public async Task A_secret_in_text_that_every_answer_cleans_is_not_refused(string place)
    {
        _ = Plant(place);

        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);

        Assert.True(preview.IsSuccess, preview.IsError ? preview.Error.Message : null);
    }

    // why: a new property on one of these fails here until it has a place above (and a rule in the screen) or is listed as holding no text
    [Theory, Trait("Lane", "unit")]
    [InlineData(typeof(GraphNode), "Key Label Provenance Confidence Evidence Attributes At")]
    [InlineData(typeof(GraphEdge), "From To Type Provenance Confidence Evidence Order At Count")]
    [InlineData(typeof(EvidenceRef), "Key Span")]
    [InlineData(typeof(MapDocument), "SchemaVersion Kind Repo Nodes Edges Aliases Decisions Overrides KeyVersion Commit MapVersion ExportedAt Orphaned")]
    [InlineData(typeof(NodeAlias), "Alias Target")]
    [InlineData(typeof(DecisionRow), "Record Quote Wording Provenance At")]
    [InlineData(typeof(MapOverride), "Action Target Who At Label Other Rejection Link Undoes Proposal AllowedRejection")]
    [InlineData(typeof(ProposalPayload), "Run Repo Kind Parent Evidence Quote Generation")]
    public void Every_property_of_a_map_file_entry_is_accounted_for(Type type, string known) =>
        Assert.Equal(
            known.Split(' ').Order(StringComparer.Ordinal),
            type.GetProperties().Where(static p => p.CanWrite).Select(static p => p.Name).Order(StringComparer.Ordinal));

    /// <summary>Adds one entry that holds the scrubbed string in <paramref name="place"/> only; returns the field the refusal must name.</summary>
    private string Plant(string place)
    {
        var map = Maps.Fixture();
        var at = place.IndexOf('.', StringComparison.Ordinal);
        var (list, field) = (place[..at], place[(at + 1)..]);
        var (changed, index) = list switch
        {
            "nodes" or "edges" => InGraph(map, list, field),
            _ => Beside(map, list, field),
        };
        _world.Reader.Put(BadPath, changed, $"planted {place}");
        return string.Create(CultureInfo.InvariantCulture, $"{list}[{index}].{Named(field)}");
    }

    private static (MapDocument Map, int Index) InGraph(MapDocument map, string list, string field)
    {
        if (list == "nodes")
        {
            var (nodes, at) = With(map.Nodes, Node(field));
            return (map with { Nodes = nodes }, at);
        }

        var (edges, index) = With(map.Edges, Edge(field));
        return (map with { Edges = edges }, index);
    }

    private static (MapDocument Map, int Index) Beside(MapDocument map, string list, string field)
    {
        switch (list)
        {
            case "aliases":
                var (aliases, alias) = With(map.Aliases, Alias(field));
                return (map with { Aliases = aliases }, alias);
            case "decisions":
                var (decisions, decision) = With(map.Decisions, Decision(field));
                return (map with { Decisions = decisions }, decision);
            case "orphaned":
                var (orphaned, key) = With(map.Orphaned, Maps.Key($"code:src/{FakeScrubber.Secret}.ts"));
                return (map with { Orphaned = orphaned }, key);
            default:
                var (overrides, row) = With(map.Overrides, Override(field));
                return (map with { Overrides = overrides }, row);
        }
    }

    private static (IReadOnlyList<T> Items, int Index) With<T>(IReadOnlyList<T>? items, T planted)
    {
        List<T> all = [.. items ?? [], planted];
        return (all, all.Count - 1);
    }

    private int PlantAttributes(string attributes)
    {
        var map = Maps.Fixture();
        var (nodes, index) = With(map.Nodes, new GraphNode(Maps.Key("code:src/planted.ts"), "Planted", Attributes: Json(attributes)));
        _world.Reader.Put(BadPath, map with { Nodes = nodes }, $"planted {attributes}");
        return index;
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

    private static NodeAlias Alias(string field)
    {
        var secret = Maps.Key($"code:src/{FakeScrubber.Secret}.ts");
        var clean = Maps.Key("code:src/layout/PaneResize.ts");
        return new NodeAlias(field == "alias" ? secret : clean, field == "target" ? secret : clean);
    }

    private static DecisionRow Decision(string field) => new(
        RecordKey.From(field == "record" ? $"linear:issue/{FakeScrubber.Secret}" : "linear:issue/PLANTED-1"),
        field == "quote" ? FakeScrubber.Secret : "a quote",
        field == "wording" ? FakeScrubber.Secret : "A wording");

    private static MapOverride Override(string field)
    {
        var clean = Maps.Key("code:src/layout/PaneResize.ts");
        var secret = Maps.Key($"code:src/{FakeScrubber.Secret}.ts");
        return new MapOverride(
            OverrideAction.Move,
            field == "target" ? secret : clean,
            Text(field, "who") ?? "person",
            DateTimeOffset.UnixEpoch,
            Label: Text(field, "label"),
            Other: field == "other" ? secret : clean,
            Rejection: Text(field, "rejection"),
            Proposal: Proposal(field));
    }

    private static ProposalPayload Proposal(string field) => new(
        Text(field, "proposal.run") ?? "run-1",
        field == "proposal.repo" ? ContextRepoName.From(FakeScrubber.Secret) : Maps.Fixture().Repo,
        NodeKind.Feature,
        field == "proposal.parent" ? Maps.Key($"code:src/{FakeScrubber.Secret}.ts") : null,
        Evidence(field.Replace("proposal.", string.Empty, StringComparison.Ordinal)),
        Text(field, "proposal.quote"));

    private static string? Text(string field, string planted) => field == planted ? FakeScrubber.Secret : null;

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

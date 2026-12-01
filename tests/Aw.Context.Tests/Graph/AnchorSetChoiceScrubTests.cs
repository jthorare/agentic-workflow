using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.History;
using Aw.Context.Core.Lenses;
using Aw.Context.Core.Map;
using Aw.Context.Core.ScopeGraph;
using Aw.Context.Testing.Engine;
using Aw.Context.Tests.Map;
using Aw.Kernel.Testing;

namespace Aw.Context.Tests.Graph;

/// <summary>
/// The choices of SND-CONTEXT-003 and -037 carry map labels on every path that resolves an anchor (#4196): the history lens, a lens set over several anchors,
/// the code lens, the scoping graph and the map status with an anchor scrub a label like the node read does (#3045), so a planted secret never leaves on any of them.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class AnchorSetChoiceScrubTests : IDisposable
{
    private const string Unknown = "tab groups zzz";
    private const string Shared = "Tab groups " + FakeScrubber.Secret;
    private const string Scrubbed = "Tab groups [REDACTED:fake]";
    private static readonly string[] _keys = ["concept:tabs.tab-groups", "concept:tabs.tab-groups-2"];
    private readonly MapWorld _world = new();

    public void Dispose() => _world.Dispose();

    private static ContextScope Scope => MapWorld.HumanVia(ContextClient.Mcp);

    private Task<MapImported> Import() => _world.ImportYaml(MapWorld.Yaml(
        "schemaVersion: 1",
        "kind: authored",
        "repo: aw-split-panes",
        "nodes:",
        "  - {key: \"feature:restore\", label: \"Restore\"}",
        "  - {key: \"concept:tabs.tab-groups\", label: \"" + Shared + "\"}",
        "  - {key: \"concept:tabs.tab-groups-2\", label: \"" + Shared + "\"}"));

    private static List<string> ChoiceLabels(Kernel.Error error)
    {
        var member = Assert.Single(error.Extensions ?? Kernel.ErrorExtensions.Empty, m => m.Key == "choices");
        return [.. member.Value.EnumerateArray().Select(e => e.GetProperty("label").GetString() ?? string.Empty)];
    }

    private static List<string> Listed(Kernel.Error error, string name)
    {
        var member = Assert.Single(error.Extensions ?? Kernel.ErrorExtensions.Empty, m => m.Key == name);
        return [.. member.Value.EnumerateArray().Select(e => e.GetString() ?? string.Empty)];
    }

    private static void AssertUnknownWithScrubbedChoices(Kernel.Error error)
    {
        Assert.Equal(ContextErrors.UnknownAnchor.Code, error.Code);
        var labels = ChoiceLabels(error);
        Assert.Contains(Scrubbed, labels, StringComparer.Ordinal);
        Assert.All(labels, l => Assert.DoesNotContain(FakeScrubber.Secret, l, StringComparison.Ordinal));
    }

    private ValueTask<Kernel.Result<HistoryView>> History(string anchor) =>
        _world.Engine.History([anchor], HistoryWindow.Of(since: null, before: null).Value, MapRead.Current, Scope, MapWorld.None);

    [Fact]
    public async Task History_lists_an_unknown_names_choices_with_scrubbed_labels()
    {
        _ = await Import();

        var history = await History(Unknown);

        Assert.True(history.IsError, "an unknown anchor is refused");
        AssertUnknownWithScrubbedChoices(history.Error);
    }

    [Fact]
    public async Task A_lens_set_over_several_anchors_lists_an_unknown_names_choices_with_scrubbed_labels()
    {
        _ = await Import();

        var lenses = await _world.Engine.LensesOf([Unknown, "nope zzz"], MapRead.Current, depth: null, Scope, MapWorld.None);

        Assert.True(lenses.IsError, "no anchor resolves");
        AssertUnknownWithScrubbedChoices(lenses.Error);
    }

    [Fact]
    public async Task The_code_lens_lists_an_unknown_names_choices_with_scrubbed_labels()
    {
        _ = await Import();

        var code = await _world.Engine.Code([Unknown], draft: false, mapVersion: null, Scope, MapWorld.None);

        Assert.True(code.IsError, "an unknown anchor is refused");
        AssertUnknownWithScrubbedChoices(code.Error);
    }

    [Fact]
    public async Task Map_status_with_an_anchor_lists_an_unknown_names_choices_with_scrubbed_labels()
    {
        _ = await Import();

        var status = await _world.Map.MapStatus(Unknown, Scope, MapWorld.None);

        Assert.True(status.IsError, "an unknown anchor is refused");
        AssertUnknownWithScrubbedChoices(status.Error);
    }

    [Fact]
    public async Task The_scoping_graph_lists_an_unknown_names_choices_with_scrubbed_labels()
    {
        _ = await Import();

        var graph = await _world.Engine.ScopeGraph(new ScopeGraphQuery([Unknown], MapRead.Current, new LensRange(1, Hops: null), Brief: null, MaxNodes: 400, MaxBytes: 300_000), Scope, MapWorld.None);

        Assert.True(graph.IsError, "an unknown anchor is refused");
        AssertUnknownWithScrubbedChoices(graph.Error);
    }

    [Fact]
    public async Task History_lists_the_choices_of_a_name_shared_by_two_nodes_with_scrubbed_labels()
    {
        _ = await Import();

        var history = await History(Shared);

        Assert.True(history.IsError, "an ambiguous anchor is refused");
        Assert.Equal(ContextErrors.AmbiguousAnchor.Code, history.Error.Code);
        Assert.Equal([Scrubbed, Scrubbed], ChoiceLabels(history.Error));
    }

    [Fact]
    public async Task History_scrubs_the_detail_of_a_shared_name_and_keeps_its_candidate_keys_raw()
    {
        _ = await Import();

        var history = await History(Shared);

        Assert.True(history.IsError, "an ambiguous anchor is refused");
        Assert.Equal(ContextErrors.AmbiguousAnchor.Code, history.Error.Code);
        Assert.Equal(_keys, Listed(history.Error, "candidates"), StringComparer.Ordinal);   // why: a key is what the next ask anchors on, so it stays as stored
        Assert.DoesNotContain(FakeScrubber.Secret, history.Error.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string> AmbiguousPaths => ["history", "lens set", "code", "scope graph", "map status"];

    private async Task<Kernel.Error> AmbiguousRefusal(string path)
    {
        _ = await Import();
        var scope = Scope;
        return path switch
        {
            "history" => (await History(Shared)).Error,
            "lens set" => (await _world.Engine.LensesOf([Shared, "feature:restore"], MapRead.Current, depth: null, scope, MapWorld.None)).Error,
            "code" => (await _world.Engine.Code([Shared], draft: false, mapVersion: null, scope, MapWorld.None)).Error,
            "scope graph" => (await _world.Engine.ScopeGraph(new ScopeGraphQuery([Shared], MapRead.Current, new LensRange(1, Hops: null), Brief: null, MaxNodes: 400, MaxBytes: 300_000), scope, MapWorld.None)).Error,
            "map status" => (await _world.Map.MapStatus(Shared, scope, MapWorld.None)).Error,
            _ => throw new ArgumentOutOfRangeException(nameof(path), path, "unknown path"),
        };
    }

    [Theory]
    [MemberData(nameof(AmbiguousPaths))]
    public async Task A_name_shared_by_two_nodes_is_037_with_scrubbed_labels_and_raw_candidate_keys_on_every_path(string path)
    {
        var error = await AmbiguousRefusal(path);

        Assert.Equal(ContextErrors.AmbiguousAnchor.Code, error.Code);
        Assert.Equal([Scrubbed, Scrubbed], ChoiceLabels(error));
        Assert.DoesNotContain(FakeScrubber.Secret, error.Message, StringComparison.Ordinal);
        Assert.Equal(_keys, Listed(error, "candidates"), StringComparer.Ordinal);   // why: keys stay as stored (#4674, D1)
    }
}
